using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Rcb.Core.Protocol;

namespace Rcb.Core.Devices;

/// <summary>
/// 远控盒客户端：把"读状态、启停、切模式、写设定值"这些业务动作映射为 Modbus 事务。
/// </summary>
/// <remarks>
/// 设计要点：
/// <list type="bullet">
///   <item>所有公开方法都是异步且可取消的，调用方（UI 线程）永远不会被 IO 阻塞。</item>
///   <item>内部用 <see cref="SemaphoreSlim"/> 串行化事务，避免两个轮询/按钮并发时"抢应答"。</item>
///   <item>只对超时、CRC、帧错位做重试；设备明确返回的异常应答不重试（重试也没用）。</item>
///   <item>每次通讯都记录收发帧（Debug 级），现场排障时把日志级别调到 Debug 即可。</item>
/// </list>
/// </remarks>
public sealed class RcbClient : IAsyncDisposable
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly IRcbTransport _transport;
    private readonly RcbClientOptions _options;
    private readonly ILogger<RcbClient> _logger;
    private bool _disposed;

    /// <summary>创建客户端。</summary>
    public RcbClient(IRcbTransport transport, RcbClientOptions options, ILogger<RcbClient>? logger = null)
    {
        ArgumentNullException.ThrowIfNull(transport);
        ArgumentNullException.ThrowIfNull(options);
        options.Validate();

        _transport = transport;
        _options = options;
        _logger = logger ?? NullLogger<RcbClient>.Instance;
    }

    /// <summary>通道是否已打开。</summary>
    public bool IsConnected => _transport.IsOpen;

    /// <summary>本次连接使用的行为参数。</summary>
    public RcbClientOptions Options => _options;

    /// <summary>打开通道。</summary>
    public Task OpenAsync(CancellationToken cancellationToken = default) =>
        _transport.OpenAsync(cancellationToken);

    /// <summary>关闭通道。</summary>
    public Task CloseAsync() => _transport.CloseAsync();

    /// <summary>读取一次运行状态（true = 运行中）。</summary>
    public async Task<bool> ReadRunStateAsync(CancellationToken cancellationToken = default)
    {
        var coils = await ReadCoilsAsync(RcbMap.RunStateAddress, 1, cancellationToken).ConfigureAwait(false);

        // 协议约定：0 表示运行，1 表示停止
        return !coils[0];
    }

    /// <summary>读取当前输出电压与输出电流（已换算为 V / A）。</summary>
    public async Task<(double Voltage, double Current)> ReadMeasurementsAsync(CancellationToken cancellationToken = default)
    {
        var registers = await ReadInputRegistersAsync(RcbMap.MeasurementStartAddress, 2, cancellationToken)
            .ConfigureAwait(false);

        return (RcbScaling.ToEngineering(registers[0], _options.RatedVoltage),
                RcbScaling.ToEngineering(registers[1], _options.RatedCurrent));
    }

    /// <summary>读取一次完整快照（电压、电流、运行状态）。</summary>
    public async Task<RcbSnapshot> ReadSnapshotAsync(CancellationToken cancellationToken = default)
    {
        var (voltage, current) = await ReadMeasurementsAsync(cancellationToken).ConfigureAwait(false);
        var isRunning = await ReadRunStateAsync(cancellationToken).ConfigureAwait(false);
        return new RcbSnapshot(voltage, current, isRunning);
    }

    /// <summary>读取输入寄存器。</summary>
    public async Task<ushort[]> ReadInputRegistersAsync(
        ushort startAddress,
        ushort count,
        CancellationToken cancellationToken = default)
    {
        var request = RcbRequest.ReadInputRegisters(_options.SlaveAddress, startAddress, count);
        return await ExecuteAsync(
            request,
            (req, resp) => RcbResponse.ReadRegisters(req, resp, count),
            cancellationToken).ConfigureAwait(false);
    }

    /// <summary>读取线圈状态。</summary>
    public async Task<bool[]> ReadCoilsAsync(
        ushort startAddress,
        ushort count,
        CancellationToken cancellationToken = default)
    {
        var request = RcbRequest.ReadCoils(_options.SlaveAddress, startAddress, count);
        return await ExecuteAsync(
            request,
            (req, resp) => RcbResponse.ReadCoils(req, resp, count),
            cancellationToken).ConfigureAwait(false);
    }

    /// <summary>启动设备。</summary>
    public Task StartAsync(CancellationToken cancellationToken = default) =>
        WriteCoilAsync(RcbMap.StartStopAddress, StartPayload, cancellationToken);

    /// <summary>停止设备。</summary>
    public Task StopAsync(CancellationToken cancellationToken = default) =>
        WriteCoilAsync(RcbMap.StartStopAddress, StopPayload, cancellationToken);

    /// <summary>切换稳压 / 稳流模式。</summary>
    public Task SetRegulationModeAsync(RegulationMode mode, CancellationToken cancellationToken = default)
    {
        var payload = mode switch
        {
            RegulationMode.Voltage => _options.UseLegacyCoilPayload
                ? RcbCoilValue.LegacyHigh
                : RcbCoilValue.StandardOn,
            RegulationMode.Current => _options.UseLegacyCoilPayload
                ? RcbCoilValue.LegacyLow
                : RcbCoilValue.StandardOff,
            _ => throw new ArgumentOutOfRangeException(nameof(mode), mode, "未知的工作模式。"),
        };

        return WriteCoilAsync(RcbMap.RegulationModeAddress, payload, cancellationToken);
    }

    /// <summary>写入设定电压（V）。</summary>
    public Task WriteVoltageAsync(double voltage, CancellationToken cancellationToken = default) =>
        WriteRegisterAsync(
            RcbMap.SetVoltageAddress,
            RcbScaling.ToRaw(voltage, _options.RatedVoltage),
            cancellationToken);

    /// <summary>写入设定电流（A）。</summary>
    public Task WriteCurrentAsync(double current, CancellationToken cancellationToken = default) =>
        WriteRegisterAsync(
            RcbMap.SetCurrentAddress,
            RcbScaling.ToRaw(current, _options.RatedCurrent),
            cancellationToken);

    /// <summary>写入软启动时间（秒，0~3599）。</summary>
    public Task WriteSoftStartAsync(int seconds, CancellationToken cancellationToken = default)
    {
        if (seconds is < 0 or > RcbMap.MaxSoftStartSeconds)
        {
            throw new ArgumentOutOfRangeException(
                nameof(seconds),
                seconds,
                $"软启动时间必须在 0~{RcbMap.MaxSoftStartSeconds} 秒之间。");
        }

        return WriteRegisterAsync(RcbMap.SoftStartAddress, (ushort)seconds, cancellationToken);
    }

    /// <summary>
    /// 依次写入设定电压、设定电流、软启动时间。
    /// </summary>
    /// <remarks>
    /// 固件协议里有功能码 16（连续写多个寄存器），但原固件未验证过该功能，
    /// 因此这里保守地用三次功能码 06 完成；三次写入之间不是原子的，失败时会抛出第一次出错的异常。
    /// </remarks>
    public async Task WriteSetpointsAsync(
        double voltage,
        double current,
        int softStartSeconds,
        CancellationToken cancellationToken = default)
    {
        var voltageRaw = RcbScaling.ToRaw(voltage, _options.RatedVoltage);
        var currentRaw = RcbScaling.ToRaw(current, _options.RatedCurrent);

        if (softStartSeconds is < 0 or > RcbMap.MaxSoftStartSeconds)
        {
            throw new ArgumentOutOfRangeException(
                nameof(softStartSeconds),
                softStartSeconds,
                $"软启动时间必须在 0~{RcbMap.MaxSoftStartSeconds} 秒之间。");
        }

        await WriteRegisterAsync(RcbMap.SetVoltageAddress, voltageRaw, cancellationToken).ConfigureAwait(false);
        await WriteRegisterAsync(RcbMap.SetCurrentAddress, currentRaw, cancellationToken).ConfigureAwait(false);
        await WriteRegisterAsync(RcbMap.SoftStartAddress, (ushort)softStartSeconds, cancellationToken)
            .ConfigureAwait(false);
    }

    /// <summary>释放底层通道。</summary>
    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        await _transport.DisposeAsync().ConfigureAwait(false);
        _gate.Dispose();
    }

    private ushort StartPayload => _options.UseLegacyCoilPayload ? RcbCoilValue.LegacyLow : RcbCoilValue.StandardOn;

    private ushort StopPayload => _options.UseLegacyCoilPayload ? RcbCoilValue.LegacyHigh : RcbCoilValue.StandardOff;

    private async Task WriteCoilAsync(ushort address, ushort payload, CancellationToken cancellationToken)
    {
        var request = RcbRequest.WriteSingleCoil(_options.SlaveAddress, address, payload);
        await ExecuteAsync(
            request,
            (req, resp) =>
            {
                RcbResponse.EnsureEcho(req, resp);
                return true;
            },
            cancellationToken).ConfigureAwait(false);
    }

    private async Task WriteRegisterAsync(ushort address, ushort value, CancellationToken cancellationToken)
    {
        var request = RcbRequest.WriteSingleRegister(_options.SlaveAddress, address, value);
        await ExecuteAsync(
            request,
            (req, resp) =>
            {
                RcbResponse.EnsureEcho(req, resp);
                return true;
            },
            cancellationToken).ConfigureAwait(false);
    }

    /// <summary>执行一次事务：串行化 → 收发 → 解析，遇到可恢复错误按配置重试。</summary>
    private async Task<T> ExecuteAsync<T>(
        byte[] request,
        Func<byte[], byte[], T> parse,
        CancellationToken cancellationToken)
    {
        var attempts = _options.Retries + 1;

        for (var attempt = 1; attempt <= attempts; attempt++)
        {
            await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                if (_logger.IsEnabled(LogLevel.Debug))
                {
                    _logger.LogDebug("发送 {Frame}", Crc16.ToHexString(request));
                }

                var response = await _transport
                    .ExchangeAsync(request, _options.Timeout, cancellationToken)
                    .ConfigureAwait(false);

                if (_logger.IsEnabled(LogLevel.Debug))
                {
                    _logger.LogDebug("接收 {Frame}", Crc16.ToHexString(response));
                }

                return parse(request, response);
            }
            catch (RcbException ex) when (attempt < attempts && IsTransient(ex))
            {
                _logger.LogWarning(
                    ex,
                    "通讯失败（第 {Attempt}/{Total} 次）：{Frame}，{Delay} ms 后重试",
                    attempt,
                    attempts,
                    Crc16.ToHexString(request),
                    _options.RetryDelay.TotalMilliseconds);
            }
            catch (IOException ex) when (attempt < attempts)
            {
                _logger.LogWarning(
                    ex,
                    "串口 IO 异常（第 {Attempt}/{Total} 次）：{Frame}，{Delay} ms 后重试",
                    attempt,
                    attempts,
                    Crc16.ToHexString(request),
                    _options.RetryDelay.TotalMilliseconds);
            }
            finally
            {
                _gate.Release();
            }

            await Task.Delay(_options.RetryDelay, cancellationToken).ConfigureAwait(false);
        }

        // 正常情况下最后一次尝试失败会直接抛出原异常，这里只是让编译器满意。
        throw new RcbTimeoutException("通讯重试次数已用尽。");
    }

    private static bool IsTransient(RcbException exception) =>
        exception is RcbTimeoutException or RcbCrcException or RcbFrameException;
}