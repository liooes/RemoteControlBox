using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using Rcb.Core.Devices;

namespace Rcb.App.Services;

/// <summary>通讯状态。</summary>
public enum ConnectionStatus
{
    /// <summary>未连接。</summary>
    Disconnected,

    /// <summary>正在打开串口并握手。</summary>
    Connecting,

    /// <summary>通讯正常。</summary>
    Online,

    /// <summary>通讯异常（超时、CRC 错误等），轮询仍在继续尝试。</summary>
    Fault,
}

/// <summary>
/// 设备状态快照的界面绑定对象。
/// </summary>
/// <remarks>
/// 由后台轮询线程更新、UI 线程读取。WPF 对<em>标量</em>属性的 <c>PropertyChanged</c> 会自动编组到 UI 线程，
/// 因此这里不需要手写 <c>Dispatcher.Invoke</c>；集合类属性则必须在 UI 线程更新（本类不含集合）。
/// </remarks>
public sealed partial class DeviceState : ObservableObject
{
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ConnectionText))]
    [NotifyPropertyChangedFor(nameof(RunStateText))]
    [NotifyPropertyChangedFor(nameof(VoltageText))]
    [NotifyPropertyChangedFor(nameof(CurrentText))]
    private ConnectionStatus _connection = ConnectionStatus.Disconnected;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(VoltageText))]
    private double _voltage;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CurrentText))]
    private double _current;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(RunStateText))]
    private bool _isRunning;

    // 设备不回读控制模式，这个值只代表本机最后一次下发成功的模式；
    // 初值取稳压（设备上电默认），断开 / 重连都不清空，避免分段控件出现"两个都没选中"的空状态
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ModeText))]
    private RegulationMode? _mode = RegulationMode.Voltage;

    [ObservableProperty]
    private string? _lastError;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(LastUpdateText))]
    private DateTimeOffset? _lastUpdated;

    [ObservableProperty]
    private bool _isBusy;

    /// <summary>通讯状态文字。</summary>
    public string ConnectionText => Connection switch
    {
        ConnectionStatus.Disconnected => "未连接",
        ConnectionStatus.Connecting => "连接中",
        ConnectionStatus.Online => "通讯正常",
        ConnectionStatus.Fault => "通讯异常",
        _ => "—",
    };

    /// <summary>运行状态文字。</summary>
    public string RunStateText => Connection == ConnectionStatus.Online
        ? (IsRunning ? "运行" : "停止")
        : "—";

    /// <summary>当前电压显示（保留一位小数，与协议分辨率匹配）。</summary>
    public string VoltageText => Connection == ConnectionStatus.Disconnected
        ? "—"
        : Voltage.ToString("F1", CultureInfo.CurrentCulture);

    /// <summary>当前电流显示。</summary>
    public string CurrentText => Connection == ConnectionStatus.Disconnected
        ? "—"
        : Current.ToString("F1", CultureInfo.CurrentCulture);

    /// <summary>工作模式文字。设备不提供回读，切模式成功后才更新，未切换过则显示 —。</summary>
    public string ModeText => Mode switch
    {
        RegulationMode.Voltage => "稳压",
        RegulationMode.Current => "稳流",
        _ => "—",
    };

    /// <summary>最近一次成功采样的时间。</summary>
    public string LastUpdateText => LastUpdated is { } time
        ? time.ToLocalTime().ToString("HH:mm:ss", CultureInfo.CurrentCulture)
        : "—";
}