namespace Rcb.Core.Protocol;

/// <summary>请求帧构造器。所有帧统一为 8 字节：地址 + 功能码 + 4 字节数据 + 2 字节 CRC。</summary>
public static class RcbRequest
{
    /// <summary>构造"读线圈"请求（功能码 02）。</summary>
    public static byte[] ReadCoils(byte slaveAddress, ushort startAddress, ushort count)
    {
        ValidateCount(count);
        return Build(slaveAddress, RcbFunction.ReadCoils, startAddress, count);
    }

    /// <summary>构造"读输入寄存器"请求（功能码 04）。</summary>
    public static byte[] ReadInputRegisters(byte slaveAddress, ushort startAddress, ushort count)
    {
        ValidateCount(count);
        return Build(slaveAddress, RcbFunction.ReadInputRegisters, startAddress, count);
    }

    /// <summary>构造"写单个线圈"请求（功能码 05）。<paramref name="payload"/> 见 <see cref="RcbCoilValue"/>。</summary>
    public static byte[] WriteSingleCoil(byte slaveAddress, ushort address, ushort payload) =>
        Build(slaveAddress, RcbFunction.WriteSingleCoil, address, payload);

    /// <summary>构造"写单个寄存器"请求（功能码 06）。</summary>
    public static byte[] WriteSingleRegister(byte slaveAddress, ushort address, ushort value) =>
        Build(slaveAddress, RcbFunction.WriteSingleRegister, address, value);

    private static byte[] Build(byte slaveAddress, RcbFunction function, ushort first, ushort second)
    {
        if (slaveAddress is < RcbMap.MinSlaveAddress or > RcbMap.MaxSlaveAddress)
        {
            throw new ArgumentOutOfRangeException(
                nameof(slaveAddress),
                slaveAddress,
                $"从站地址必须在 {RcbMap.MinSlaveAddress}~{RcbMap.MaxSlaveAddress} 之间。");
        }

        var frame = new byte[8];
        frame[0] = slaveAddress;
        frame[1] = (byte)function;
        frame[2] = (byte)(first >> 8);
        frame[3] = (byte)(first & 0xFF);
        frame[4] = (byte)(second >> 8);
        frame[5] = (byte)(second & 0xFF);
        Crc16.Write(frame.AsSpan(0, 6), frame.AsSpan(6, 2));
        return frame;
    }

    private static void ValidateCount(ushort count)
    {
        if (count is 0 or > 125)
        {
            throw new ArgumentOutOfRangeException(nameof(count), count, "读取数量必须在 1~125 之间。");
        }
    }
}