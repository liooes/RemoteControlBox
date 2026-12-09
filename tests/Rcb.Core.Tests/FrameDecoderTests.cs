using Rcb.Core.Protocol;

namespace Rcb.Core.Tests;

/// <summary>帧长判定（把字节流切成整帧的核心逻辑）。</summary>
public class FrameDecoderTests
{
    [Fact]
    public void TryGetExpectedLength_ReturnsFalse_WhenHeaderIncomplete()
    {
        Assert.False(FrameDecoder.TryGetExpectedLength([], out _));
        Assert.False(FrameDecoder.TryGetExpectedLength([0x01], out _));
        Assert.False(FrameDecoder.TryGetExpectedLength([0x01, 0x04], out _));
    }

    /// <summary>读寄存器应答：地址 + 功能码 + 字节数 + 数据 + CRC。</summary>
    [Fact]
    public void TryGetExpectedLength_ReadRegisters_UsesByteCount()
    {
        var header = new byte[] { 0x01, 0x04, 0x04 };

        var known = FrameDecoder.TryGetExpectedLength(header, out var length);

        Assert.True(known);
        Assert.Equal(9, length);
    }

    /// <summary>读线圈应答：1 个字节的数据。</summary>
    [Fact]
    public void TryGetExpectedLength_ReadCoils_UsesByteCount()
    {
        var header = new byte[] { 0x01, 0x02, 0x01 };

        var known = FrameDecoder.TryGetExpectedLength(header, out var length);

        Assert.True(known);
        Assert.Equal(6, length);
    }

    /// <summary>异常应答固定 5 字节。</summary>
    [Fact]
    public void TryGetExpectedLength_ExceptionResponse_IsFiveBytes()
    {
        var known = FrameDecoder.TryGetExpectedLength([0x01, 0x84], out var length);

        Assert.True(known);
        Assert.Equal(5, length);
    }

    /// <summary>写类应答是原样回显，固定 8 字节。</summary>
    [Theory]
    [InlineData(0x05)]
    [InlineData(0x06)]
    [InlineData(0x10)]
    public void TryGetExpectedLength_WriteResponse_IsEightBytes(byte function)
    {
        var known = FrameDecoder.TryGetExpectedLength([0x01, function], out var length);

        Assert.True(known);
        Assert.Equal(8, length);
    }
}