using Rcb.Core.Protocol;

namespace Rcb.Core.Tests;

/// <summary>CRC-16/Modbus 实现校验。</summary>
public class Crc16Tests
{
    /// <summary>标准检查值：CRC-16/MODBUS("123456789") = 0x4B37。</summary>
    [Fact]
    public void Compute_MatchesStandardCheckValue()
    {
        var data = "123456789"u8;

        Assert.Equal(0x4B37, Crc16.Compute(data));
    }

    /// <summary>协议文档给出的读电压电流请求帧：01 04 00 00 00 02 71 CB。</summary>
    [Fact]
    public void Compute_MatchesProtocolDocumentFrame()
    {
        byte[] frame = [0x01, 0x04, 0x00, 0x00, 0x00, 0x02];

        Assert.Equal(0xCB71, Crc16.Compute(frame));
    }

    /// <summary>校验和低字节在前。</summary>
    [Fact]
    public void Write_PutsLowByteFirst()
    {
        byte[] payload = [0x01, 0x04, 0x00, 0x00, 0x00, 0x02];
        var destination = new byte[2];

        Crc16.Write(payload, destination);

        Assert.Equal(0x71, destination[0]);
        Assert.Equal(0xCB, destination[1]);
    }

    /// <summary>完整帧校验。</summary>
    [Fact]
    public void IsValid_AcceptsCorrectFrame_And_RejectsTamperedFrame()
    {
        byte[] frame = [0x01, 0x04, 0x00, 0x00, 0x00, 0x02, 0x71, 0xCB];

        Assert.True(Crc16.IsValid(frame));

        frame[3] = 0x01;
        Assert.False(Crc16.IsValid(frame));
    }

    /// <summary>过于短小的数据不能当作合法帧。</summary>
    [Fact]
    public void IsValid_RejectsTooShortFrame()
    {
        Assert.False(Crc16.IsValid([0x01, 0x02]));
    }

    /// <summary>十六进制格式化，用于日志。</summary>
    [Fact]
    public void ToHexString_FormatsWithSpaces()
    {
        Assert.Equal("01 04 00 00 00 02 71 CB", Crc16.ToHexString([0x01, 0x04, 0x00, 0x00, 0x00, 0x02, 0x71, 0xCB]));
        Assert.Equal(string.Empty, Crc16.ToHexString([]));
    }
}