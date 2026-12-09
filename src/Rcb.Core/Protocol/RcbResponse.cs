namespace Rcb.Core.Protocol;

/// <summary>应答帧校验与解析。</summary>
/// <remarks>
/// 原项目在收数后只比较了首字节，注释里写"并且 CRC 校验成功"但并未真的校验。
/// 这里把校验拆成独立的、可单测的一步：长度 → 从站地址 → CRC → 异常应答 → 功能码。
/// </remarks>
public static class RcbResponse
{
    /// <summary>校验应答帧是否属于本次请求，不合法时抛出对应异常。</summary>
    public static void Validate(byte[] request, byte[] response)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(response);

        if (response.Length < FrameDecoder.MinFrameLength)
        {
            throw new RcbFrameException(
                $"应答长度不足：收到 {response.Length} 字节，最短 {FrameDecoder.MinFrameLength} 字节（{Crc16.ToHexString(response)}）。");
        }

        if (response[0] != request[0])
        {
            throw new RcbFrameException(
                $"从站地址不匹配：期望 0x{request[0]:X2}，实际 0x{response[0]:X2}（{Crc16.ToHexString(response)}）。");
        }

        if (!Crc16.IsValid(response))
        {
            throw new RcbCrcException($"CRC 校验失败（{Crc16.ToHexString(response)}）。");
        }

        // 异常应答：功能码最高位置 1，第 3 字节为异常码
        if ((response[1] & 0x80) != 0)
        {
            throw new RcbDeviceException(request[1], response[2]);
        }

        if (response[1] != request[1])
        {
            throw new RcbFrameException(
                $"功能码不匹配：期望 0x{request[1]:X2}，实际 0x{response[1]:X2}（{Crc16.ToHexString(response)}）。");
        }
    }

    /// <summary>解析"读输入寄存器"应答，返回按地址顺序排列的寄存器值。</summary>
    public static ushort[] ReadRegisters(byte[] request, byte[] response, int count)
    {
        Validate(request, response);

        var expectedByteCount = count * 2;
        if (response[2] != expectedByteCount || response.Length != 3 + expectedByteCount + 2)
        {
            throw new RcbFrameException(
                $"寄存器应答长度不符：期望 {count} 个寄存器（{expectedByteCount} 字节），实际声明 {response[2]} 字节、整帧 {response.Length} 字节。");
        }

        var values = new ushort[count];
        for (var index = 0; index < count; index++)
        {
            var offset = 3 + (index * 2);
            values[index] = (ushort)((response[offset] << 8) | response[offset + 1]);
        }

        return values;
    }

    /// <summary>解析"读线圈"应答，返回按地址顺序排列的布尔值。</summary>
    public static bool[] ReadCoils(byte[] request, byte[] response, int count)
    {
        Validate(request, response);

        var expectedByteCount = (count + 7) / 8;
        if (response[2] != expectedByteCount || response.Length != 3 + expectedByteCount + 2)
        {
            throw new RcbFrameException(
                $"线圈应答长度不符：期望 {expectedByteCount} 字节，实际声明 {response[2]} 字节、整帧 {response.Length} 字节。");
        }

        var values = new bool[count];
        for (var index = 0; index < count; index++)
        {
            values[index] = (response[3 + (index / 8)] & (1 << (index % 8))) != 0;
        }

        return values;
    }

    /// <summary>校验写操作的应答是否为请求帧的原样回显。</summary>
    public static void EnsureEcho(byte[] request, byte[] response)
    {
        Validate(request, response);

        if (response.Length != request.Length || !response.AsSpan().SequenceEqual(request))
        {
            throw new RcbFrameException(
                $"写操作应答与请求不一致：请求 {Crc16.ToHexString(request)}，应答 {Crc16.ToHexString(response)}。");
        }
    }
}