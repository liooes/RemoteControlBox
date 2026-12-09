using Rcb.Core.Protocol;

namespace Rcb.Core.Devices;

/// <summary>原始寄存器值与工程值（电压 V / 电流 A）之间的换算。</summary>
/// <remarks>
/// 协议约定 12 位满量程：0 → 0，4096 → 额定满值。
/// 原项目把这套公式散落在各处（读、写、UI 显示三份），改一处漏两处，这里收敛成唯一实现。
/// </remarks>
public static class RcbScaling
{
    /// <summary>原始值 → 工程值。</summary>
    public static double ToEngineering(ushort raw, double ratedFullScale) => raw * ratedFullScale / RcbMap.FullScale;

    /// <summary>
    /// 工程值 → 原始值（四舍五入，越界抛出）。
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">设定值超过额定值或为负数。</exception>
    public static ushort ToRaw(double value, double ratedFullScale)
    {
        if (!double.IsFinite(value) || value < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(value), value, "设定值必须是非负数。");
        }

        if (!double.IsFinite(ratedFullScale) || ratedFullScale <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(ratedFullScale), ratedFullScale, "额定值必须大于 0。");
        }

        var raw = (int)Math.Round(value * RcbMap.FullScale / ratedFullScale, MidpointRounding.AwayFromZero);
        if (raw > RcbMap.FullScale)
        {
            throw new ArgumentOutOfRangeException(
                nameof(value),
                value,
                $"设定值不能超过额定值 {ratedFullScale}，换算后的原始值 {raw} 已超出满量程 {RcbMap.FullScale}。");
        }

        return (ushort)raw;
    }

    /// <summary>该额定值下 1 个原始值对应的工程值（用于界面提示分辨率）。</summary>
    public static double Resolution(double ratedFullScale) => ratedFullScale / RcbMap.FullScale;
}