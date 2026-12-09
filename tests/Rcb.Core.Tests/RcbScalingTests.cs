using Rcb.Core.Devices;

namespace Rcb.Core.Tests;

/// <summary>原始值与工程值换算（协议文档中的样例即测试用例）。</summary>
public class RcbScalingTests
{
    /// <summary>文档 4.2：额定 12 V、原始 0x0800 → 6 V。</summary>
    [Fact]
    public void ToEngineering_UsesDocumentExampleForVoltage()
    {
        Assert.Equal(6.0, RcbScaling.ToEngineering(0x0800, 12), 6);
    }

    /// <summary>文档 4.2：额定 1000 A、原始 0x0400 → 250 A。</summary>
    [Fact]
    public void ToEngineering_UsesDocumentExampleForCurrent()
    {
        Assert.Equal(250.0, RcbScaling.ToEngineering(0x0400, 1000), 6);
    }

    /// <summary>文档 4.5：设定 6 V、额定 12 V → 2048。</summary>
    [Fact]
    public void ToRaw_MatchesDocumentVoltageExample()
    {
        Assert.Equal(2048, RcbScaling.ToRaw(6, 12));
    }

    /// <summary>文档 4.6：设定 500 A、额定 3400 A → 602（0x025A）。</summary>
    [Fact]
    public void ToRaw_MatchesDocumentCurrentExample()
    {
        Assert.Equal(602, RcbScaling.ToRaw(500, 3400));
    }

    /// <summary>满量程。</summary>
    [Fact]
    public void ToRaw_FullScale_Is4096()
    {
        Assert.Equal(4096, RcbScaling.ToRaw(12, 12));
        Assert.Equal(4096, RcbScaling.ToRaw(1000, 1000));
    }

    /// <summary>超过额定值不换算成溢出值，而是直接报错（原版会算出 >0xFFFF 的非法寄存器值）。</summary>
    [Fact]
    public void ToRaw_Throws_WhenValueExceedsRated()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => RcbScaling.ToRaw(13, 12));
    }

    /// <summary>负数没有物理意义。</summary>
    [Fact]
    public void ToRaw_Throws_WhenNegative()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => RcbScaling.ToRaw(-0.1, 12));
    }

    /// <summary>额定值必须为正。</summary>
    [Fact]
    public void ToRaw_Throws_WhenRatedIsZero()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => RcbScaling.ToRaw(1, 0));
    }

    /// <summary>分辨率提示：1000 A / 4096 ≈ 0.24 A。</summary>
    [Fact]
    public void Resolution_IsRatedOverFullScale()
    {
        Assert.Equal(1000.0 / 4096, RcbScaling.Resolution(1000), 9);
    }
}