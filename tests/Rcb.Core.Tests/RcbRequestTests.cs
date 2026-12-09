using Rcb.Core.Protocol;

namespace Rcb.Core.Tests;

/// <summary>请求帧构造，断言与协议文档中的范例逐字节一致。</summary>
public class RcbRequestTests
{
    /// <summary>文档 4.2：读取当前电压电流（功能码 04）。</summary>
    [Fact]
    public void ReadInputRegisters_MatchesDocumentExample()
    {
        var frame = RcbRequest.ReadInputRegisters(0x01, 0x0000, 2);

        Assert.Equal(new byte[] { 0x01, 0x04, 0x00, 0x00, 0x00, 0x02, 0x71, 0xCB }, frame);
    }

    /// <summary>文档 4.1：读取运行状态（功能码 02）。</summary>
    [Fact]
    public void ReadCoils_MatchesDocumentExample()
    {
        var frame = RcbRequest.ReadCoils(0x01, 0x0000, 1);

        Assert.Equal(0x01, frame[0]);
        Assert.Equal(0x02, frame[1]);
        Assert.Equal(0x00, frame[2]);
        Assert.Equal(0x00, frame[3]);
        Assert.Equal(0x00, frame[4]);
        Assert.Equal(0x01, frame[5]);
        Assert.True(Crc16.IsValid(frame));
    }

    /// <summary>文档 4.5：写入设定电压 6 V（功能码 06，原始值 0x0800）。</summary>
    [Fact]
    public void WriteSingleRegister_MatchesDocumentExample()
    {
        var frame = RcbRequest.WriteSingleRegister(0x01, RcbMap.SetVoltageAddress, 0x0800);

        Assert.Equal(new byte[] { 0x01, 0x06, 0x00, 0x00, 0x08, 0x00, 0x8E, 0x0A }, frame);
    }

    /// <summary>文档 4.3：停止远控盒（功能码 05，数据字 FF 00）。</summary>
    [Fact]
    public void WriteSingleCoil_MatchesDocumentExample()
    {
        var frame = RcbRequest.WriteSingleCoil(0x01, RcbMap.StartStopAddress, 0xFF00);

        Assert.Equal(new byte[] { 0x01, 0x05, 0x00, 0x00, 0xFF, 0x00, 0x8C, 0x3A }, frame);
    }

    /// <summary>从站地址越界应当立即失败，而不是发出一个非法帧。</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(248)]
    public void Build_RejectsInvalidSlaveAddress(byte address)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => RcbRequest.ReadCoils(address, 0, 1));
    }

    /// <summary>读取数量为 0 无意义。</summary>
    [Fact]
    public void Build_RejectsZeroCount()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => RcbRequest.ReadInputRegisters(0x01, 0, 0));
    }
}