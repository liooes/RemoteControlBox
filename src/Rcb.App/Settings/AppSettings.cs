using Rcb.Serial;

namespace Rcb.App.Settings;

/// <summary>应用设置（appsettings.json 提供默认值，用户改动落到 %APPDATA%\Rcb\settings.json）。</summary>
public sealed class AppSettings
{
    /// <summary>串口参数。</summary>
    public SerialConnectionSettings Serial { get; set; } = new();

    /// <summary>额定电压 / 额定电流（标定值，需管理员密码才能改）。</summary>
    public CalibrationSettings Calibration { get; set; } = new();

    /// <summary>轮询参数。</summary>
    public PollingSettings Polling { get; set; } = new();

    /// <summary>连接成功后是否自动切到稳压模式（原版的行为，默认关闭，避免静默改动设备状态）。</summary>
    public bool AutoSwitchToVoltageOnConnect { get; set; }

    /// <summary>深拷贝，避免界面改动直接污染正在使用的实例。</summary>
    public AppSettings Clone() => new()
    {
        Serial = Serial.Clone(),
        Calibration = Calibration.Clone(),
        Polling = Polling.Clone(),
        AutoSwitchToVoltageOnConnect = AutoSwitchToVoltageOnConnect,
    };
}

/// <summary>标定参数。</summary>
public sealed class CalibrationSettings
{
    /// <summary>额定电压（V）。</summary>
    public double RatedVoltage { get; set; } = 12;

    /// <summary>额定电流（A）。</summary>
    public double RatedCurrent { get; set; } = 1000;

    /// <summary>校验取值范围。</summary>
    public void Validate()
    {
        if (!double.IsFinite(RatedVoltage) || RatedVoltage <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(RatedVoltage), RatedVoltage, "额定电压必须大于 0。");
        }

        if (!double.IsFinite(RatedCurrent) || RatedCurrent <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(RatedCurrent), RatedCurrent, "额定电流必须大于 0。");
        }
    }

    /// <summary>复制。</summary>
    public CalibrationSettings Clone() => new()
    {
        RatedVoltage = RatedVoltage,
        RatedCurrent = RatedCurrent,
    };
}

/// <summary>轮询参数。</summary>
public sealed class PollingSettings
{
    /// <summary>采样间隔（ms）。</summary>
    public int IntervalMilliseconds { get; set; } = 200;

    /// <summary>单次应答超时（ms）。</summary>
    public int TimeoutMilliseconds { get; set; } = 500;

    /// <summary>重试次数。</summary>
    public int Retries { get; set; } = 2;

    /// <summary>校验并钳制到安全区间。</summary>
    public void Validate()
    {
        if (IntervalMilliseconds is < 50 or > 5000)
        {
            throw new ArgumentOutOfRangeException(
                nameof(IntervalMilliseconds),
                IntervalMilliseconds,
                "采样间隔必须在 50~5000 ms 之间。");
        }

        if (TimeoutMilliseconds is < 50 or > 10000)
        {
            throw new ArgumentOutOfRangeException(
                nameof(TimeoutMilliseconds),
                TimeoutMilliseconds,
                "超时时间必须在 50~10000 ms 之间。");
        }

        if (Retries is < 0 or > 10)
        {
            throw new ArgumentOutOfRangeException(nameof(Retries), Retries, "重试次数必须在 0~10 之间。");
        }
    }

    /// <summary>复制。</summary>
    public PollingSettings Clone() => new()
    {
        IntervalMilliseconds = IntervalMilliseconds,
        TimeoutMilliseconds = TimeoutMilliseconds,
        Retries = Retries,
    };
}