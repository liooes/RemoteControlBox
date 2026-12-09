using System.IO.Ports;
using System.Runtime.InteropServices;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Rcb.Core.Devices;
using Rcb.Core.Protocol;

namespace Rcb.Serial;

/// <summary>
/// 串口传输实现：串口只打开一次，按期望帧长收满整帧后才返回。
/// </summary>
/// <remarks>
/// 与原实现的关键差异：
/// <list type="bullet">
///   <item>不再"每条命令开关一次串口"，避免几十毫秒的开销与 DTR 抖动导致的设备复位；</item>
///   <item>不再 <c>Thread.Sleep(50)</c> 猜数据是否到齐，改为按协议推算帧长（<see cref="FrameDecoder"/>）；</item>
///   <item>所有读写都在 <see cref="SemaphoreSlim"/> 内串行执行，不会出现两条命令的应答互相串台；</item>
///   <item>超时、打不开串口等情况抛出语义明确的异常，而不是静默返回字符串。</item>
/// </list>
/// 说明：<see cref="SerialPort.BaseStream"/> 的异步读在 Windows 上并不响应取消令牌，
/// 因此这里用带 <see cref="SerialPort.ReadTimeout"/> 的同步读 + <c>Task.Run</c> 包裹，
/// 由超时机制保证不会永久阻塞（每次事务最多占用一个线程池线程一个超时周期）。
/// </remarks>
public sealed class SerialPortTransport : IRcbTransport
{
    private readonly SerialConnectionSettings _settings;
    private readonly ILogger<SerialPortTransport> _logger;
    private readonly SemaphoreSlim _ioGate = new(1, 1);
    private SerialPort? _port;
    private bool _disposed;

    /// <summary>创建串口传输。</summary>
    /// <exception cref="ArgumentException">参数不合法。</exception>
    public SerialPortTransport(SerialConnectionSettings settings, ILogger<SerialPortTransport>? logger = null)
    {
        ArgumentNullException.ThrowIfNull(settings);
        settings.Validate();

        _settings = settings.Clone();
        _logger = logger ?? NullLogger<SerialPortTransport>.Instance;
    }

    /// <inheritdoc />
    public bool IsOpen => _port is { IsOpen: true };

    /// <inheritdoc />
    public Task OpenAsync(CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        cancellationToken.ThrowIfCancellationRequested();

        if (IsOpen)
        {
            return Task.CompletedTask;
        }

        var port = new SerialPort(
            _settings.PortName,
            _settings.BaudRate,
            _settings.Parity,
            _settings.DataBits,
            _settings.StopBits)
        {
            Handshake = Handshake.None,
            DtrEnable = _settings.DtrEnable,
            RtsEnable = _settings.RtsEnable,
            WriteTimeout = 1000,
            ReadTimeout = 500,
            ReadBufferSize = 1024,
        };

        try
        {
            port.Open();
            port.DiscardInBuffer();
            port.DiscardOutBuffer();
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or ArgumentException or InvalidOperationException)
        {
            port.Dispose();
            throw new RcbConnectionException($"打开串口 {_settings.PortName} 失败：{ex.Message}", ex);
        }

        _port = port;
        _logger.LogInformation(
            "串口已打开：{PortName} {BaudRate} {DataBits} {Parity} {StopBits} 从站 {SlaveAddress}",
            _settings.PortName,
            _settings.BaudRate,
            _settings.DataBits,
            _settings.Parity,
            _settings.StopBits,
            _settings.SlaveAddress);
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task CloseAsync()
    {
        var port = Interlocked.Exchange(ref _port, null);
        if (port is null)
        {
            return Task.CompletedTask;
        }

        try
        {
            if (port.IsOpen)
            {
                port.Close();
            }
        }
        catch (IOException ex)
        {
            _logger.LogWarning(ex, "关闭串口 {PortName} 时出现异常，已忽略。", _settings.PortName);
        }
        finally
        {
            port.Dispose();
        }

        _logger.LogInformation("串口已关闭：{PortName}", _settings.PortName);
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public async Task<byte[]> ExchangeAsync(
        ReadOnlyMemory<byte> request,
        TimeSpan timeout,
        CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(timeout, TimeSpan.Zero);

        var port = _port ?? throw new InvalidOperationException("串口尚未打开。");
        var requestBytes = request.ToArray();

        await _ioGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return await Task
                .Run(() => ExchangeBlocking(port, requestBytes, timeout, cancellationToken), cancellationToken)
                .ConfigureAwait(false);
        }
        finally
        {
            _ioGate.Release();
        }
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        await CloseAsync().ConfigureAwait(false);
        _ioGate.Dispose();
    }

    private static byte[] ExchangeBlocking(
        SerialPort port,
        byte[] request,
        TimeSpan timeout,
        CancellationToken cancellationToken)
    {
        try
        {
            port.DiscardInBuffer();
            port.Write(request, 0, request.Length);
        }
        catch (Exception ex) when (ex is IOException or TimeoutException or InvalidOperationException)
        {
            throw new RcbConnectionException($"发送数据失败：{ex.Message}", ex);
        }

        var received = new List<byte>(32);
        var chunk = new byte[64];
        var deadline = Environment.TickCount64 + (long)timeout.TotalMilliseconds;

        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var buffered = CollectionsMarshal.AsSpan(received);
            if (FrameDecoder.TryGetExpectedLength(buffered, out var expectedLength) && received.Count >= expectedLength)
            {
                return received.GetRange(0, expectedLength).ToArray();
            }

            var remaining = deadline - Environment.TickCount64;
            if (remaining <= 0)
            {
                throw new RcbTimeoutException(
                    $"等待应答超时（{timeout.TotalMilliseconds:F0} ms，已收到 {received.Count} 字节：{Crc16.ToHexString(buffered)}）。");
            }

            port.ReadTimeout = (int)Math.Min(remaining, int.MaxValue);

            int read;
            try
            {
                read = port.Read(chunk, 0, chunk.Length);
            }
            catch (TimeoutException ex)
            {
                throw new RcbTimeoutException(
                    $"等待应答超时（{timeout.TotalMilliseconds:F0} ms，已收到 {received.Count} 字节：{Crc16.ToHexString(buffered)}）。",
                    ex);
            }
            catch (IOException ex)
            {
                throw new RcbConnectionException($"读取串口数据失败：{ex.Message}", ex);
            }

            if (read <= 0)
            {
                throw new RcbTimeoutException("串口返回 0 字节，设备可能已断电或线路断开。");
            }

            for (var index = 0; index < read; index++)
            {
                received.Add(chunk[index]);
            }
        }
    }
}