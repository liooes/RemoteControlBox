namespace Rcb.Core.Protocol;

/// <summary>帧长判定器，用于把串口上的字节流切成完整的 RTU 帧。</summary>
/// <remarks>
/// 原项目靠 <c>Thread.Sleep(50)</c> 猜"数据应该到齐了"，一旦设备响应慢或线路被拆包就会读废。
/// 这里改为按协议推算期望帧长，只有凑满整帧才交给上层解析。
/// </remarks>
public static class FrameDecoder
{
    /// <summary>最短完整帧长度（异常应答为 5 字节）。</summary>
    public const int MinFrameLength = 5;

    /// <summary>
    /// 根据已收到的字节推算整帧长度。
    /// </summary>
    /// <param name="buffer">已累积的字节。</param>
    /// <param name="length">整帧长度（含 CRC）。</param>
    /// <returns>字节不足以判断时返回 false。</returns>
    public static bool TryGetExpectedLength(ReadOnlySpan<byte> buffer, out int length)
    {
        length = 0;
        if (buffer.Length < 2)
        {
            return false;
        }

        var function = buffer[1];

        // 异常应答：功能码最高位置 1，帧长固定 5 字节
        if ((function & 0x80) != 0)
        {
            length = 5;
            return true;
        }

        // 读类应答带 1 字节的字节计数，长度依赖该计数
        if (function is (byte)RcbFunction.ReadCoils or (byte)RcbFunction.ReadInputRegisters)
        {
            if (buffer.Length < 3)
            {
                return false;
            }

            length = 3 + buffer[2] + 2;
            return true;
        }

        // 写类应答是请求帧的原样回显，固定 8 字节
        length = 8;
        return true;
    }
}