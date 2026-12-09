namespace Rcb.Core.Protocol;

/// <summary>远控盒通讯相关异常的基类，便于上层一次性捕获。</summary>
public abstract class RcbException : Exception
{
    protected RcbException(string message) : base(message)
    {
    }

    protected RcbException(string message, Exception? innerException) : base(message, innerException)
    {
    }
}

/// <summary>设备在超时时间内没有应答，或应答不完整。</summary>
public sealed class RcbTimeoutException : RcbException
{
    public RcbTimeoutException(string message) : base(message)
    {
    }

    public RcbTimeoutException(string message, Exception? innerException) : base(message, innerException)
    {
    }
}

/// <summary>收到的帧 CRC 校验不通过（线路干扰、波特率不匹配、帧错位等）。</summary>
public sealed class RcbCrcException : RcbException
{
    public RcbCrcException(string message) : base(message)
    {
    }
}

/// <summary>帧结构不符合协议（长度、从站地址、功能码不匹配）。</summary>
public sealed class RcbFrameException : RcbException
{
    public RcbFrameException(string message) : base(message)
    {
    }
}

/// <summary>通道本身不可用：串口打不开、被占用、已拔出。</summary>
public sealed class RcbConnectionException : RcbException
{
    public RcbConnectionException(string message) : base(message)
    {
    }

    public RcbConnectionException(string message, Exception? innerException) : base(message, innerException)
    {
    }
}

/// <summary>设备按 Modbus 规范返回了异常应答（功能码最高位置 1）。</summary>
public sealed class RcbDeviceException : RcbException
{
    public RcbDeviceException(byte functionCode, byte exceptionCode)
        : base($"设备返回异常应答：功能码 0x{functionCode:X2}，异常码 0x{exceptionCode:X2}（{Describe(exceptionCode)}）。")
    {
        FunctionCode = functionCode;
        ExceptionCode = exceptionCode;
    }

    /// <summary>原始功能码（不含最高位）。</summary>
    public byte FunctionCode { get; }

    /// <summary>Modbus 异常码。</summary>
    public byte ExceptionCode { get; }

    private static string Describe(byte code) => code switch
    {
        0x01 => "非法功能码",
        0x02 => "非法数据地址",
        0x03 => "非法数据值",
        0x04 => "从站设备故障",
        0x05 => "已受理，正在处理",
        0x06 => "从站设备忙",
        0x08 => "存储奇偶校验错误",
        0x0A => "网关路径不可用",
        0x0B => "网关目标设备无响应",
        _ => "未知异常码",
    };
}