using Rcb.Core.Protocol;

namespace Rcb.Core.Tests;

/// <summary>应答帧校验与解析。</summary>
public class RcbResponseTests
{
    private static readonly byte[] ReadRegistersRequest = RcbRequest.ReadInputRegisters(0x01, 0x0000, 2);

    /// <summary>正常应答：0x0800（6 V）与 0x0400（250 A）。</summary>
    [Fact]
    public void ReadRegisters_ParsesBigEndianValues()
    {
        var response = BuildReadRegistersResponse(0x01, 0x0800, 0x0400);

        var values = RcbResponse.ReadRegisters(ReadRegistersRequest, response, 2);

        Assert.Equal(0x0800, values[0]);
        Assert.Equal(0x0400, values[1]);
    }

    /// <summary>CRC 错误必须被识别出来，而不是把脏数据当成读数。</summary>
    [Fact]
    public void Validate_Throws_WhenCrcInvalid()
    {
        var response = BuildReadRegistersResponse(0x01, 0x0800, 0x0400);
        response[^1] ^= 0xFF;

        Assert.Throws<RcbCrcException>(() => RcbResponse.Validate(ReadRegistersRequest, response));
    }

    /// <summary>从站地址不匹配（接错设备/地址配错）。</summary>
    [Fact]
    public void Validate_Throws_WhenSlaveAddressDiffers()
    {
        var response = BuildReadRegistersResponse(0x02, 0x0800, 0x0400);

        Assert.Throws<RcbFrameException>(() => RcbResponse.Validate(ReadRegistersRequest, response));
    }

    /// <summary>功能码最高位置 1 表示设备主动报错，应抛出带异常码的异常。</summary>
    [Fact]
    public void Validate_ThrowsDeviceException_WhenExceptionResponse()
    {
        var response = BuildExceptionResponse(0x01, 0x84, 0x02);

        var exception = Assert.Throws<RcbDeviceException>(() => RcbResponse.Validate(ReadRegistersRequest, response));

        Assert.Equal(0x04, exception.FunctionCode);
        Assert.Equal(0x02, exception.ExceptionCode);
        Assert.Contains("非法数据地址", exception.Message, StringComparison.Ordinal);
    }

    /// <summary>字节计数与实际数据长度不符。</summary>
    [Fact]
    public void ReadRegisters_Throws_WhenByteCountMismatch()
    {
        var response = BuildReadRegistersResponse(0x01, 0x0800, 0x0400);
        response[2] = 0x02;

        Assert.ThrowsAny<RcbException>(() => RcbResponse.ReadRegisters(ReadRegistersRequest, response, 2));
    }

    /// <summary>写操作的应答必须是原样回显。</summary>
    [Fact]
    public void EnsureEcho_AcceptsIdenticalFrame_And_RejectsDifferentFrame()
    {
        var request = RcbRequest.WriteSingleRegister(0x01, RcbMap.SetVoltageAddress, 0x0800);

        RcbResponse.EnsureEcho(request, request.ToArray());

        var other = RcbRequest.WriteSingleRegister(0x01, RcbMap.SetVoltageAddress, 0x0C00);
        Assert.Throws<RcbFrameException>(() => RcbResponse.EnsureEcho(request, other));
    }

    /// <summary>读线圈应答：bit0 = 1 表示停止。</summary>
    [Theory]
    [InlineData(new byte[] { 0x00 }, false)]
    [InlineData(new byte[] { 0x01 }, true)]
    public void ReadCoils_ParsesBit(byte[] payload, bool expected)
    {
        var request = RcbRequest.ReadCoils(0x01, 0x0000, 1);
        var response = BuildReadCoilsResponse(0x01, payload);

        var values = RcbResponse.ReadCoils(request, response, 1);

        Assert.Equal(expected, values[0]);
    }

    internal static byte[] BuildReadRegistersResponse(byte slave, params ushort[] values)
    {
        var frame = new List<byte> { slave, (byte)RcbFunction.ReadInputRegisters, (byte)(values.Length * 2) };
        foreach (var value in values)
        {
            frame.Add((byte)(value >> 8));
            frame.Add((byte)(value & 0xFF));
        }

        return AppendCrc(frame);
    }

    internal static byte[] BuildReadCoilsResponse(byte slave, byte[] data)
    {
        var frame = new List<byte> { slave, (byte)RcbFunction.ReadCoils, (byte)data.Length };
        frame.AddRange(data);
        return AppendCrc(frame);
    }

    internal static byte[] BuildExceptionResponse(byte slave, byte functionWithHighBit, byte exceptionCode)
    {
        var frame = new List<byte> { slave, functionWithHighBit, exceptionCode };
        return AppendCrc(frame);
    }

    internal static byte[] AppendCrc(List<byte> frame)
    {
        var array = new byte[frame.Count + 2];
        frame.CopyTo(array);
        Crc16.Write(array.AsSpan(0, frame.Count), array.AsSpan(frame.Count, 2));
        return array;
    }
}