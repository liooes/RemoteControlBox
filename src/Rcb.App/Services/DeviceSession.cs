using Microsoft.Extensions.Logging;
using Rcb.App.Settings;
using Rcb.Core.Devices;
using Rcb.Core.Protocol;
using Rcb.Serial;

namespace Rcb.App.Services;

/// <summary>
/// 设备会话：负责建立连接、维持后台轮询、把业务动作转发给 <see cref="RcbClient"/>。
/// </summary>
/// <remarks>
/// 原版把"轮询线程 + 线程 Abort + rcb == null 判断 + UI 空转等待"混在窗口代码里，
/// 三个线程共用一个 <c>isBusy</c> 布尔量做互斥，既会卡死也难测试。
/// 这里把生命周期收敛到一个会话对象：连接即启动轮询任务，断开即取消并等待任务退出。
/// </remarks>
public sealed class DeviceSession : IAsyncDisposable
{
    private readonly ILogger<DeviceSession> _logger;
    private readonly ILoggerFactory _loggerFactory;
    private RcbClient? _client;
    private CancellationTokenSource? _pollCts;
    private Task? _pollTask;
    private bool _disposed;

    /// <summary>创建会话。</summary>
    public DeviceSession(ILogger<DeviceSession> logger, ILoggerFactory loggerFactory)
    {
        _logger = logger;
        _loggerFactory = loggerFactory;
    }

    /// <summary>供界面绑定的设备状态。</summary>
    public DeviceState State { get; } = new();

    /// <summary>是否已连接。</summary>
    public bool IsConnected => _client is { IsConnected: true };

    /// <summary>
    /// 连接设备：打开串口、做一次握手采样、成功后启动后台轮询。
    /// </summary>
    /// <param name="simulate"><see langword="true"/> 时连接内置模拟器而不是真实串口（演示模式）。</param>
    /// <exception cref="RcbException">串口打不开或握手失败。</exception>
    public async Task ConnectAsync(
        SerialConnectionSettings serialSettings,
        CalibrationSettings calibration,
        PollingSettings polling,
        bool simulate = false,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(serialSettings);
        ArgumentNullException.ThrowIfNull(calibration);
        ArgumentNullException.ThrowIfNull(polling);

        await DisconnectAsync().ConfigureAwait(false);

        calibration.Validate();
        polling.Validate();

        State.Connection = ConnectionStatus.Connecting;
        State.Mode = null;
        State.LastError = null;
        State.IsBusy = true;

        var options = new RcbClientOptions
        {
            SlaveAddress = serialSettings.SlaveAddress,
            Timeout = TimeSpan.FromMilliseconds(polling.TimeoutMilliseconds),
            Retries = polling.Retries,
            RatedVoltage = calibration.RatedVoltage,
            RatedCurrent = calibration.RatedCurrent,
        };

        IRcbTransport transport = simulate
            ? new RcbDeviceSimulator(serialSettings.SlaveAddress)
            : new SerialPortTransport(serialSettings, _loggerFactory.CreateLogger<SerialPortTransport>());

        var client = new RcbClient(transport, options, _loggerFactory.CreateLogger<RcbClient>());

        try
        {
            await client.OpenAsync(cancellationToken).ConfigureAwait(false);

            // 握手：真正读一次数据，确认波特率/校验位/地址都对
            var snapshot = await client.ReadSnapshotAsync(cancellationToken).ConfigureAwait(false);
            Apply(snapshot);

            _client = client;
            State.Connection = ConnectionStatus.Online;
            _pollCts = new CancellationTokenSource();
            _pollTask = Task.Run(() => PollLoopAsync(client, polling, _pollCts.Token), CancellationToken.None);

            _logger.LogInformation(
                "已连接 {Target}，握手读数：{Voltage:F2} V / {Current:F2} A，状态 {Running}",
                simulate ? "内置模拟器（演示模式）" : serialSettings.ToString(),
                snapshot.Voltage,
                snapshot.Current,
                snapshot.IsRunning ? "运行" : "停止");
        }
        catch
        {
            await client.DisposeAsync().ConfigureAwait(false);
            State.Connection = ConnectionStatus.Fault;
            throw;
        }
        finally
        {
            State.IsBusy = false;
        }
    }

    /// <summary>断开连接并停止轮询。</summary>
    public async Task DisconnectAsync()
    {
        var cts = Interlocked.Exchange(ref _pollCts, null);
        cts?.Cancel();

        if (_pollTask is { } pollTask)
        {
            try
            {
                await pollTask.ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                // 正常取消
            }

            _pollTask = null;
        }

        cts?.Dispose();

        var client = Interlocked.Exchange(ref _client, null);
        if (client is not null)
        {
            await client.DisposeAsync().ConfigureAwait(false);
        }

        State.Connection = ConnectionStatus.Disconnected;
        State.Mode = null;
        State.LastError = null;
        State.LastUpdated = null;
        State.IsBusy = false;
    }

    /// <summary>启动设备。</summary>
    public Task StartAsync(CancellationToken cancellationToken = default) =>
        ExecuteAsync(client => client.StartAsync(cancellationToken), cancellationToken);

    /// <summary>停止设备。</summary>
    public Task StopAsync(CancellationToken cancellationToken = default) =>
        ExecuteAsync(client => client.StopAsync(cancellationToken), cancellationToken);

    /// <summary>切换稳压 / 稳流。</summary>
    public async Task SetModeAsync(RegulationMode mode, CancellationToken cancellationToken = default)
    {
        await ExecuteAsync(client => client.SetRegulationModeAsync(mode, cancellationToken), cancellationToken)
            .ConfigureAwait(false);
        State.Mode = mode;
    }

    /// <summary>写入设定电压、设定电流与软启动时间。</summary>
    public Task WriteSetpointsAsync(
        double voltage,
        double current,
        int softStartSeconds,
        CancellationToken cancellationToken = default) =>
        ExecuteAsync(
            client => client.WriteSetpointsAsync(voltage, current, softStartSeconds, cancellationToken),
            cancellationToken);

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        await DisconnectAsync().ConfigureAwait(false);
    }

    private async Task ExecuteAsync(Func<RcbClient, Task> action, CancellationToken cancellationToken)
    {
        var client = _client ?? throw new InvalidOperationException("设备尚未连接，请先打开串口。");

        State.IsBusy = true;
        try
        {
            await action(client).ConfigureAwait(false);
        }
        catch (RcbException ex)
        {
            State.LastError = ex.Message;
            throw;
        }
        finally
        {
            State.IsBusy = false;
        }
    }

    private async Task PollLoopAsync(RcbClient client, PollingSettings polling, CancellationToken cancellationToken)
    {
        var interval = TimeSpan.FromMilliseconds(polling.IntervalMilliseconds);

        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                var snapshot = await client.ReadSnapshotAsync(cancellationToken).ConfigureAwait(false);
                Apply(snapshot);
                State.Connection = ConnectionStatus.Online;
                State.LastError = null;
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (RcbException ex)
            {
                _logger.LogWarning(ex, "轮询失败，{Interval} ms 后重试", polling.IntervalMilliseconds);
                State.Connection = ConnectionStatus.Fault;
                State.LastError = ex.Message;
            }
            catch (InvalidOperationException ex)
            {
                _logger.LogWarning(ex, "轮询期间连接已失效，停止轮询。");
                State.Connection = ConnectionStatus.Fault;
                State.LastError = ex.Message;
                break;
            }

            try
            {
                await Task.Delay(interval, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    private void Apply(RcbSnapshot snapshot)
    {
        State.Voltage = snapshot.Voltage;
        State.Current = snapshot.Current;
        State.IsRunning = snapshot.IsRunning;
        State.LastUpdated = DateTimeOffset.Now;
    }
}