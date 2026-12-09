using Rcb.Core.Protocol;

namespace Rcb.Core.Devices;

/// <summary>稳压 / 稳流工作模式。</summary>
public enum RegulationMode
{
    /// <summary>稳压（固件数据字 0xFF00）。</summary>
    Voltage,

    /// <summary>稳流（固件数据字 0x00FF）。</summary>
    Current,
}

/// <summary>一次采样得到的状态快照。</summary>
/// <param name="Voltage">当前输出电压（已按额定值换算，单位 V）。</param>
/// <param name="Current">当前输出电流（已按额定值换算，单位 A）。</param>
/// <param name="IsRunning">设备是否处于运行状态。</param>
public readonly record struct RcbSnapshot(double Voltage, double Current, bool IsRunning);

/// <summary>客户端行为参数。</summary>
public sealed class RcbClientOptions
{
    /// <summary>从站地址（默认 1，与原设备出厂设置一致）。</summary>
    public byte SlaveAddress { get; set; } = 1;

    /// <summary>单次应答超时。</summary>
    public TimeSpan Timeout { get; set; } = TimeSpan.FromMilliseconds(500);

    /// <summary>通讯失败后的重试次数（只对超时和 CRC 错误重试）。</summary>
    public int Retries { get; set; } = 2;

    /// <summary>重试间隔。</summary>
    public TimeSpan RetryDelay { get; set; } = TimeSpan.FromMilliseconds(60);

    /// <summary>额定电压（V），用于原始值与工程值换算。</summary>
    public double RatedVoltage { get; set; } = 12;

    /// <summary>额定电流（A），用于原始值与工程值换算。</summary>
    public double RatedCurrent { get; set; } = 1000;

    /// <summary>
    /// 是否按固件的非标准数据字写线圈（默认 true，保持与现有设备兼容）。
    /// 详见 docs/PROTOCOL.md 中「非标准数据字」一节。
    /// </summary>
    public bool UseLegacyCoilPayload { get; set; } = true;

    /// <summary>校验参数合法性，不合法直接抛出，避免带着错误配置去跑现场。</summary>
    public void Validate()
    {
        if (SlaveAddress is < RcbMap.MinSlaveAddress or > RcbMap.MaxSlaveAddress)
        {
            throw new ArgumentOutOfRangeException(
                nameof(SlaveAddress),
                SlaveAddress,
                $"从站地址必须在 {RcbMap.MinSlaveAddress}~{RcbMap.MaxSlaveAddress} 之间。");
        }

        if (Timeout <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(Timeout), Timeout, "超时时间必须大于 0。");
        }

        if (Retries < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(Retries), Retries, "重试次数不能为负数。");
        }

        if (!double.IsFinite(RatedVoltage) || RatedVoltage <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(RatedVoltage), RatedVoltage, "额定电压必须大于 0。");
        }

        if (!double.IsFinite(RatedCurrent) || RatedCurrent <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(RatedCurrent), RatedCurrent, "额定电流必须大于 0。");
        }
    }
}