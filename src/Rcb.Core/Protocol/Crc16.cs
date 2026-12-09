using System.Text;

namespace Rcb.Core.Protocol;

/// <summary>
/// Modbus RTU 使用的 CRC-16（多项式 0xA001，初值 0xFFFF，校验和低字节在前）。
/// </summary>
/// <remarks>
/// 与原项目 <c>CRC.CRC16</c> 的算法完全一致（同一份 Modbus 规范），
/// 区别只在于这里是无分配实现，并且把"写入"和"校验"拆成了独立方法，便于单测。
/// </remarks>
public static class Crc16
{
    /// <summary>计算 CRC-16 数值（未经字节序重排）。</summary>
    public static ushort Compute(ReadOnlySpan<byte> data)
    {
        ushort crc = 0xFFFF;
        foreach (var value in data)
        {
            crc ^= value;
            for (var bit = 0; bit < 8; bit++)
            {
                crc = (crc & 1) != 0
                    ? (ushort)((crc >> 1) ^ 0xA001)
                    : (ushort)(crc >> 1);
            }
        }

        return crc;
    }

    /// <summary>把校验和按"低字节在前"写入目标缓冲区，返回写入字节数（固定 2）。</summary>
    public static int Write(ReadOnlySpan<byte> payload, Span<byte> destination)
    {
        if (destination.Length < 2)
        {
            throw new ArgumentException("校验和缓冲区至少需要 2 字节。", nameof(destination));
        }

        var crc = Compute(payload);
        destination[0] = (byte)(crc & 0xFF);
        destination[1] = (byte)(crc >> 8);
        return 2;
    }

    /// <summary>校验整帧（最后两个字节为校验和）。</summary>
    public static bool IsValid(ReadOnlySpan<byte> frame)
    {
        if (frame.Length < 4)
        {
            return false;
        }

        var crc = Compute(frame[..^2]);
        return frame[^2] == (byte)(crc & 0xFF) && frame[^1] == (byte)(crc >> 8);
    }

    /// <summary>把帧格式化为便于日志阅读的十六进制串（如 "01 04 00 00 00 02 71 CB"）。</summary>
    public static string ToHexString(ReadOnlySpan<byte> data)
    {
        if (data.IsEmpty)
        {
            return string.Empty;
        }

        var hex = Convert.ToHexString(data);
        var builder = new StringBuilder(hex.Length + (hex.Length / 2));
        for (var index = 0; index < hex.Length; index += 2)
        {
            if (index > 0)
            {
                builder.Append(' ');
            }

            builder.Append(hex, index, 2);
        }

        return builder.ToString();
    }
}