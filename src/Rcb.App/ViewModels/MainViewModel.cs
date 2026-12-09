using System.ComponentModel;
using System.Globalization;
using System.IO.Ports;
using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using Rcb.App.Services;
using Rcb.App.Settings;
using Rcb.Core.Devices;
using Rcb.Core.Protocol;
using Rcb.Serial;

namespace Rcb.App.ViewModels;

/// <summary>主界面的 ViewModel。</summary>
/// <remarks>
/// 与原版最本质的区别：这里没有任何 <c>while</c> 空转、没有 <c>Thread</c>、没有 <c>Thread.Abort</c>、
/// 没有在 UI 线程上做串口 IO。所有耗时动作都是 await 的异步命令，按钮通过 CanExecute 自动禁用。
/// </remarks>
public sealed partial class MainViewModel : ObservableObject, IAsyncDisposable
{
    private readonly DeviceSession _session;
    private readonly IUserSettingsStore _settingsStore;
    private readonly IDialogService _dialog;
    private readonly ILogger<MainViewModel> _logger;
    private readonly bool _demoMode;
    private readonly SynchronizationContext? _uiContext = SynchronizationContext.Current;
    private CancellationTokenSource? _toastCts;

    [ObservableProperty]
    private string? _selectedPort;

    [ObservableProperty]
    private int _selectedBaudRate = 9600;

    [ObservableProperty]
    private Parity _selectedParity = Parity.None;

    [ObservableProperty]
    private StopBits _selectedStopBits = StopBits.Two;

    [ObservableProperty]
    private int _slaveAddress = 1;

    [ObservableProperty]
    private string _setVoltageText = "0";

    [ObservableProperty]
    private string _setCurrentText = "0";

    [ObservableProperty]
    private string _softStartText = "0";

    [ObservableProperty]
    private string _setpointHint = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ConnectButtonText))]
    [NotifyPropertyChangedFor(nameof(RunButtonText))]
    [NotifyPropertyChangedFor(nameof(RunButtonGlyph))]
    [NotifyPropertyChangedFor(nameof(RunButtonIsStop))]
    private bool _isConnected;

    [ObservableProperty]
    private string _ratedVoltageText = "—";

    [ObservableProperty]
    private string _ratedCurrentText = "—";

    [ObservableProperty]
    private string _resolutionText = string.Empty;

    /// <summary>轻提示内容。成功类反馈走这条通道，不再弹模态框打断操作。</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasToast))]
    private string? _toastMessage;

    /// <summary>是否正在显示轻提示。</summary>
    public bool HasToast => !string.IsNullOrEmpty(ToastMessage);

    /// <summary>创建主界面 ViewModel。</summary>
    public MainViewModel(
        DeviceSession session,
        IUserSettingsStore settingsStore,
        IDialogService dialog,
        AppOptions options,
        ILogger<MainViewModel> logger)
    {
        _session = session;
        _settingsStore = settingsStore;
        _dialog = dialog;
        _demoMode = options.DemoMode;
        _logger = logger;

        Device.PropertyChanged += OnDevicePropertyChanged;
        LoadFromSettings();
        RefreshPorts();
    }

    /// <summary>窗口标题（演示模式下带标注，避免被误当成真机数据）。</summary>
    public string Title => _demoMode ? "远控盒调试工具（演示模式）" : "远控盒调试工具";

    /// <summary>底部显示的版本号。</summary>
    public string VersionText { get; } =
        "v" + (typeof(MainViewModel).Assembly.GetName().Version?.ToString(3) ?? "1.0.0");

    /// <summary>
    /// 演示模式：启动后自动连上内置模拟器，写入一组示例设定值并启动输出。
    /// 仅用于 <c>--demo</c>，真实连接流程不会自动执行任何写操作。
    /// </summary>
    public async Task StartDemoAsync()
    {
        if (!_demoMode)
        {
            return;
        }

        await ToggleConnectionAsync().ConfigureAwait(true);
        if (!IsConnected)
        {
            return;
        }

        SetVoltageText = "6";
        SetCurrentText = "250";
        SoftStartText = "10";

        try
        {
            // 走会话而不是命令：演示模式不需要弹"写入成功"确认框
            await _session.WriteSetpointsAsync(6, 250, 10).ConfigureAwait(true);
            await _session.StartAsync().ConfigureAwait(true);
            Device.Mode = RegulationMode.Voltage;
        }
        catch (RcbException ex)
        {
            _logger.LogWarning(ex, "演示模式自动写入设定值失败");
        }
    }

    /// <summary>设备状态（界面直接绑定其子属性）。</summary>
    public DeviceState Device => _session.State;

    /// <summary>可用串口。</summary>
    public ObservableCollection<string> Ports { get; } = [];

    /// <summary>没有检测到任何串口（界面用来提示插入模块）。</summary>
    public bool HasNoPorts => Ports.Count == 0;

    /// <summary>常用波特率（已修正原版列表里的 "43000" 笔误）。</summary>
    public IReadOnlyList<int> BaudRates { get; } = SerialPortCatalog.CommonBaudRates;

    /// <summary>校验位选项。</summary>
    public IReadOnlyList<SelectionOption<Parity>> ParityOptions { get; } =
    [
        new("无校验", Parity.None),
        new("奇校验", Parity.Odd),
        new("偶校验", Parity.Even),
    ];

    /// <summary>停止位选项。</summary>
    public IReadOnlyList<SelectionOption<StopBits>> StopBitsOptions { get; } =
    [
        new("1 位", StopBits.One),
        new("1.5 位", StopBits.OnePointFive),
        new("2 位", StopBits.Two),
    ];

    /// <summary>连接按钮文字。</summary>
    public string ConnectButtonText => IsConnected ? "断开连接" : "连接设备";

    /// <summary>启动 / 停止按钮文字（同一个按钮，按当前运行状态切换文案）。</summary>
    public string RunButtonText => RunButtonIsStop ? "停止输出" : "启动输出";

    /// <summary>启动 / 停止按钮图标（Segoe MDL2：播放 / 停止）。</summary>
    public string RunButtonGlyph => RunButtonIsStop ? "\uE71A" : "\uE768";

    /// <summary>当前动作是否为"停止"，界面据此把按钮底色在蓝 / 红之间过渡。</summary>
    public bool RunButtonIsStop => IsConnected && Device.IsRunning;

    /// <summary>设备是否处于稳压模式（分段控件的选中态）。</summary>
    public bool IsVoltageMode => Device.Mode == RegulationMode.Voltage;

    /// <summary>设备是否处于稳流模式（分段控件的选中态）。</summary>
    public bool IsCurrentMode => Device.Mode == RegulationMode.Current;

    /// <summary>刷新串口列表。</summary>
    [RelayCommand]
    private void RefreshPorts()
    {
        var previous = SelectedPort;
        Ports.Clear();

        foreach (var name in SerialPortCatalog.GetPortNames())
        {
            Ports.Add(name);
        }

        OnPropertyChanged(nameof(HasNoPorts));

        if (Ports.Count == 0)
        {
            SelectedPort = null;
            return;
        }

        SelectedPort = previous is not null && Ports.Contains(previous)
            ? previous
            : Ports[0];
    }

    /// <summary>连接 / 断开。</summary>
    [RelayCommand]
    private async Task ToggleConnectionAsync()
    {
        if (IsConnected)
        {
            await _session.DisconnectAsync().ConfigureAwait(true);
            IsConnected = false;
            NotifyCommandStates();
            return;
        }

        if (!_demoMode && string.IsNullOrWhiteSpace(SelectedPort))
        {
            _dialog.ShowError("没有可用串口，请先插入 USB 转串口模块并点击刷新。");
            return;
        }

        var settings = _settingsStore.Current;
        var serial = new SerialConnectionSettings
        {
            PortName = SelectedPort ?? string.Empty,
            BaudRate = SelectedBaudRate,
            DataBits = 8,
            Parity = SelectedParity,
            StopBits = SelectedStopBits,
            SlaveAddress = (byte)Math.Clamp(SlaveAddress, RcbMap.MinSlaveAddress, RcbMap.MaxSlaveAddress),
        };

        try
        {
            await _session.ConnectAsync(serial, settings.Calibration, settings.Polling, _demoMode).ConfigureAwait(true);
            IsConnected = true;

            settings.Serial = serial;
            await _settingsStore.SaveAsync(settings).ConfigureAwait(true);
        }
        catch (Exception ex) when (ex is RcbException or ArgumentException or InvalidOperationException)
        {
            _logger.LogWarning(ex, "连接失败");
            IsConnected = false;
            _dialog.ShowError($"连接失败：{ex.Message}");
        }
        finally
        {
            NotifyCommandStates();
        }

        if (IsConnected && settings.AutoSwitchToVoltageOnConnect)
        {
            await SetVoltageModeAsync().ConfigureAwait(true);
        }
    }

    /// <summary>
    /// 启动 / 停止输出的同一个入口：按设备当前实际运行状态决定是下发启动还是停止。
    /// </summary>
    /// <remarks>
    /// 下发成功后先本地翻转 <see cref="DeviceState.IsRunning"/>，让按钮立刻换文案和颜色；
    /// 下一次轮询会用设备回读值覆盖它，所以不会长时间和真实状态不一致。
    /// </remarks>
    [RelayCommand(CanExecute = nameof(CanControlDevice))]
    private async Task ToggleRunAsync()
    {
        if (Device.IsBusy)
        {
            return;
        }

        var stopping = Device.IsRunning;

        await RunDeviceCommandAsync(
            () => stopping ? _session.StopAsync() : _session.StartAsync(),
            stopping ? "停止失败" : "启动失败").ConfigureAwait(true);

        if (Device.Connection == ConnectionStatus.Online)
        {
            Device.IsRunning = !stopping;
        }
    }

    /// <summary>切换到稳压模式。</summary>
    [RelayCommand(CanExecute = nameof(CanControlDevice))]
    private async Task SetVoltageModeAsync()
    {
        if (Device.IsBusy)
        {
            return;
        }

        await RunDeviceCommandAsync(
            () => _session.SetModeAsync(RegulationMode.Voltage),
            "切换稳压失败").ConfigureAwait(true);
    }

    /// <summary>切换到稳流模式。</summary>
    [RelayCommand(CanExecute = nameof(CanControlDevice))]
    private async Task SetCurrentModeAsync()
    {
        if (Device.IsBusy)
        {
            return;
        }

        await RunDeviceCommandAsync(
            () => _session.SetModeAsync(RegulationMode.Current),
            "切换稳流失败").ConfigureAwait(true);
    }

    /// <summary>写入设定电压 / 电流 / 软启动时间。</summary>
    [RelayCommand(CanExecute = nameof(CanWriteSetpoints))]
    private async Task WriteSetpointsAsync()
    {
        if (Device.IsBusy)
        {
            return;
        }

        if (!TryBuildSetpoints(out var voltage, out var current, out var softStart, out var error))
        {
            _dialog.ShowError(error ?? "设定值不合法。");
            return;
        }

        await RunDeviceCommandAsync(
            () => _session.WriteSetpointsAsync(voltage, current, softStart),
            "写入设定值失败",
            $"已写入：{voltage:F1} V / {current:F1} A / 软启动 {softStart} s").ConfigureAwait(true);
    }

    /// <summary>打开设置窗口。</summary>
    [RelayCommand]
    private void OpenSettings()
    {
        if (!_dialog.ShowSettings())
        {
            return;
        }

        LoadFromSettings();

        if (IsConnected)
        {
            _ = DisconnectForSettingsChangeAsync();
        }
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        _toastCts?.Cancel();
        _toastCts?.Dispose();
        await _session.DisposeAsync().ConfigureAwait(false);
    }

    partial void OnSetVoltageTextChanged(string value) => RefreshSetpointHint();

    partial void OnSetCurrentTextChanged(string value) => RefreshSetpointHint();

    partial void OnSoftStartTextChanged(string value) => RefreshSetpointHint();

    // CanExecute 只看"连没连上"，不看 IsBusy：一次串口事务只有几十毫秒，
    // 若跟着 IsBusy 一起禁用，三个按钮会在每次点击时同时闪一下灰。
    // 并发点击改由每个命令入口的 IsBusy 早退挡住，视觉上就不会再抖。
    private bool CanControlDevice => IsConnected;

    private bool CanWriteSetpoints =>
        IsConnected
        && TryBuildSetpoints(out _, out _, out _, out _);

    private void NotifyCommandStates()
    {
        // 轮询线程也会触发状态变化，命令刷新必须回到 UI 线程，否则会抛
        // "调用线程无法访问此对象，因为另一个线程拥有该对象"
        if (_uiContext is { } context && SynchronizationContext.Current != context)
        {
            context.Post(_ => RefreshCommands(), null);
            return;
        }

        RefreshCommands();
    }

    private void RefreshCommands()
    {
        ToggleRunCommand.NotifyCanExecuteChanged();
        SetVoltageModeCommand.NotifyCanExecuteChanged();
        SetCurrentModeCommand.NotifyCanExecuteChanged();
        WriteSetpointsCommand.NotifyCanExecuteChanged();
    }

    /// <summary>设备状态变化：刷新按钮可用性与运行按钮的文案 / 配色。</summary>
    private void OnDevicePropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(DeviceState.IsRunning) or nameof(DeviceState.Connection))
        {
            OnPropertyChanged(nameof(RunButtonText));
            OnPropertyChanged(nameof(RunButtonGlyph));
            OnPropertyChanged(nameof(RunButtonIsStop));
        }

        if (e.PropertyName is nameof(DeviceState.Mode) or nameof(DeviceState.Connection))
        {
            OnPropertyChanged(nameof(IsVoltageMode));
            OnPropertyChanged(nameof(IsCurrentMode));
        }

        NotifyCommandStates();
    }

    private async Task RunDeviceCommandAsync(
        Func<Task> action,
        string failurePrefix,
        string? successMessage = null)
    {
        try
        {
            await action().ConfigureAwait(true);
            if (successMessage is not null)
            {
                ShowToast(successMessage);
            }
        }
        catch (RcbException ex)
        {
            _logger.LogWarning(ex, "{Prefix}", failurePrefix);
            _dialog.ShowError($"{failurePrefix}：{ex.Message}");
        }
        catch (InvalidOperationException ex)
        {
            _logger.LogWarning(ex, "{Prefix}", failurePrefix);
            _dialog.ShowError($"{failurePrefix}：{ex.Message}");
        }
        finally
        {
            NotifyCommandStates();

            // 命令失败时分段控件可能已经自己翻转了选中态，这里拨回真实状态
            OnPropertyChanged(nameof(IsVoltageMode));
            OnPropertyChanged(nameof(IsCurrentMode));
        }
    }

    private async Task DisconnectForSettingsChangeAsync()
    {
        await _session.DisconnectAsync().ConfigureAwait(true);
        IsConnected = false;
        NotifyCommandStates();
        ShowToast("标定参数已更新，请重新连接设备生效");
    }

    /// <summary>
    /// 显示一条轻提示，2.6 秒后自动消失。连续调用会覆盖上一条并重新计时，
    /// 失败类信息仍然走模态对话框，保证不会被错过。
    /// </summary>
    private void ShowToast(string message)
    {
        _toastCts?.Cancel();
        _toastCts?.Dispose();

        var cts = new CancellationTokenSource();
        _toastCts = cts;
        ToastMessage = message;
        _ = ClearToastLaterAsync(cts.Token);
    }

    private async Task ClearToastLaterAsync(CancellationToken token)
    {
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(2.6), token).ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        ToastMessage = null;
    }

    private void LoadFromSettings()
    {
        var settings = _settingsStore.Current;

        SelectedBaudRate = settings.Serial.BaudRate;
        SelectedParity = settings.Serial.Parity;
        SelectedStopBits = settings.Serial.StopBits;
        SlaveAddress = settings.Serial.SlaveAddress;

        if (!string.IsNullOrWhiteSpace(settings.Serial.PortName) && Ports.Contains(settings.Serial.PortName))
        {
            SelectedPort = settings.Serial.PortName;
        }

        var calibration = settings.Calibration;
        RatedVoltageText = $"{calibration.RatedVoltage:F1} V";
        RatedCurrentText = $"{calibration.RatedCurrent:F1} A";
        // 12 位量化：每个 LSB 对应的物理量。保留 3 位小数才有意义（F2 会显示成 0.00）
        ResolutionText =
            $"{RcbScaling.Resolution(calibration.RatedVoltage):F3} V / " +
            $"{RcbScaling.Resolution(calibration.RatedCurrent):F3} A 每码";

        RefreshSetpointHint();
    }

    private void RefreshSetpointHint()
    {
        SetpointHint = TryBuildSetpoints(out _, out _, out _, out var error)
            ? string.Empty
            : error ?? "设定值不合法。";

        WriteSetpointsCommand.NotifyCanExecuteChanged();
    }

    /// <summary>解析并校验三个设定值输入框。</summary>
    private bool TryBuildSetpoints(
        out double voltage,
        out double current,
        out int softStartSeconds,
        out string? error)
    {
        voltage = 0;
        current = 0;
        softStartSeconds = 0;

        var calibration = _settingsStore.Current.Calibration;

        if (!TryParseDouble(SetVoltageText, out voltage))
        {
            error = "设定电压请输入数字。";
            return false;
        }

        if (voltage < 0 || voltage > calibration.RatedVoltage)
        {
            error = $"设定电压应在 0 ~ {calibration.RatedVoltage:F1} V 之间。";
            return false;
        }

        if (!TryParseDouble(SetCurrentText, out current))
        {
            error = "设定电流请输入数字。";
            return false;
        }

        if (current < 0 || current > calibration.RatedCurrent)
        {
            error = $"设定电流应在 0 ~ {calibration.RatedCurrent:F1} A 之间。";
            return false;
        }

        if (!int.TryParse(SoftStartText, NumberStyles.Integer, CultureInfo.CurrentCulture, out softStartSeconds))
        {
            error = "软启动时间请输入整数秒。";
            return false;
        }

        if (softStartSeconds < 0 || softStartSeconds > RcbMap.MaxSoftStartSeconds)
        {
            error = $"软启动时间应在 0 ~ {RcbMap.MaxSoftStartSeconds} 秒之间。";
            return false;
        }

        error = null;
        return true;
    }

    private static bool TryParseDouble(string? text, out double value)
    {
        value = 0;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        return double.TryParse(text, NumberStyles.Float, CultureInfo.CurrentCulture, out value)
            || double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value);
    }
}

/// <summary>下拉框"显示名 + 值"的通用选项。</summary>
/// <typeparam name="T">值类型。</typeparam>
/// <param name="Display">显示文案。</param>
/// <param name="Value">实际值。</param>
public sealed record SelectionOption<T>(string Display, T Value);