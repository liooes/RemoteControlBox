namespace Rcb.Core.Protocol;

/// <summary>协议中实际用到的 Modbus 功能码。</summary>
public enum RcbFunction : byte
{
    /// <summary>读线圈（原项目用于读运行状态）。</summary>
    ReadCoils = 0x02,

    /// <summary>读输入寄存器（原项目用于读当前电压/电流）。</summary>
    ReadInputRegisters = 0x04,

    /// <summary>写单个线圈（原项目用于启停、稳压/稳流切换）。</summary>
    WriteSingleCoil = 0x05,

    /// <summary>写单个寄存器（原项目用于写设定电压/电流/软启动时间）。</summary>
    WriteSingleRegister = 0x06,
}

/// <summary>
/// 远控盒的寄存器 / 线圈地址表。
/// </summary>
/// <remarks>
/// 取自原项目《远控盒通讯协议.docx》与《远控盒设计文档.docx》的"通信地址汇总"，
/// 详细说明见仓库 docs/PROTOCOL.md。地址均为 0 基（协议文档中的十六进制/十进制两列在此合并为 1 基地址）。
/// </remarks>
public static class RcbMap
{
    /// <summary>12 位满量程：0 对应 0，4096 对应额定满值。</summary>
    public const int FullScale = 4096;

    /// <summary>软启动时间上限（秒），协议规定 0~3599。</summary>
    public const int MaxSoftStartSeconds = 3599;

    /// <summary>从站地址下限。</summary>
    public const byte MinSlaveAddress = 1;

    /// <summary>从站地址上限。</summary>
    public const byte MaxSlaveAddress = 247;

    /// <summary>运行状态线圈地址（功能码 02 读，0=运行 1=停止）。</summary>
    public const ushort RunStateAddress = 0x0000;

    /// <summary>稳压/稳流切换线圈地址（功能码 05 写）。</summary>
    public const ushort RegulationModeAddress = 0x0001;

    /// <summary>启动/停止线圈地址（功能码 05 写）。</summary>
    public const ushort StartStopAddress = 0x0000;

    /// <summary>当前电压/电流寄存器起始地址（功能码 04 读，连续 2 个寄存器）。</summary>
    public const ushort MeasurementStartAddress = 0x0000;

    /// <summary>设定电压寄存器地址（功能码 06 写）。</summary>
    public const ushort SetVoltageAddress = 0x0000;

    /// <summary>设定电流寄存器地址（功能码 06 写）。</summary>
    public const ushort SetCurrentAddress = 0x0001;

    /// <summary>软启动时间寄存器地址（功能码 06 写，单位秒）。</summary>
    public const ushort SoftStartAddress = 0x0002;
}

/// <summary>
/// 写入线圈时使用的数据字。
/// </summary>
/// <remarks>
/// 按 Modbus 规范，写单个线圈的数据字只能是 0xFF00（置位）或 0x0000（复位）。
/// 但原固件在 0x0000（启停）与 0x0001（稳压/稳流）两个地址上反向使用 0x00FF，
/// 见 docs/PROTOCOL.md 「非标准数据字」一节。默认保留固件既有行为以保证兼容，
/// 若以后固件改成标准写法，把 <c>RcbClientOptions.UseLegacyCoilPayload</c> 设为 false 即可。
/// </remarks>
public static class RcbCoilValue
{
    /// <summary>标准 Modbus 置位。</summary>
    public const ushort StandardOn = 0xFF00;

    /// <summary>标准 Modbus 复位。</summary>
    public const ushort StandardOff = 0x0000;

    /// <summary>固件实际使用的"高字"（停止 / 稳压）。</summary>
    public const ushort LegacyHigh = 0xFF00;

    /// <summary>固件实际使用的"低字"（启动 / 稳流）。</summary>
    public const ushort LegacyLow = 0x00FF;
}