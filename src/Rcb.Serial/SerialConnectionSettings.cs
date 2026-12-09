using System.IO.Ports;
using Rcb.Core.Protocol;

namespace Rcb.Serial;

/// <summary>串口连接参数（可直接序列化到设置文件）。</summary>
public sealed class SerialConnectionSettings
{
    /// <summary>串口号，例如 "COM4"。</summary>
    public string PortName { get; set; } = string.Empty;

    /// <summary>波特率。</summary>
    public int BaudRate { get; set; } = 9600;

    /// <summary>数据位。</summary>
    public int DataBits { get; set; } = 8;

    /// <summary>校验位（原设备默认无校验）。</summary>
    public Parity Parity { get; set; } = Parity.None;

    /// <summary>停止位（原设备使用 2 位停止位）。</summary>
    public StopBits StopBits { get; set; } = StopBits.Two;

    /// <summary>从站地址。</summary>
    public byte SlaveAddress { get; set; } = 1;

    /// <summary>是否拉高 DTR（部分 USB 转串口模块需要）。</summary>
    public bool DtrEnable { get; set; } = true;

    /// <summary>是否拉高 RTS。</summary>
    public bool RtsEnable { get; set; } = true;

    /// <summary>校验参数合法性。</summary>
    /// <exception cref="ArgumentException">参数不合法。</exception>
    public void Validate()
    {
        if (string.IsNullOrWhiteSpace(PortName))
        {
            throw new ArgumentException("串口号不能为空。", nameof(PortName));
        }

        if (BaudRate <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(BaudRate), BaudRate, "波特率必须大于 0。");
        }

        if (DataBits is < 5 or > 8)
        {
            throw new ArgumentOutOfRangeException(nameof(DataBits), DataBits, "数据位必须在 5~8 之间。");
        }

        if (SlaveAddress is < RcbMap.MinSlaveAddress or > RcbMap.MaxSlaveAddress)
        {
            throw new ArgumentOutOfRangeException(
                nameof(SlaveAddress),
                SlaveAddress,
                $"从站地址必须在 {RcbMap.MinSlaveAddress}~{RcbMap.MaxSlaveAddress} 之间。");
        }

        // Windows 只允许 1.5 位停止位与 5 位数据位组合，其他组合 SerialPort 打开时会直接抛异常
        if (StopBits == StopBits.OnePointFive && DataBits != 5)
        {
            throw new ArgumentException($"1.5 位停止位只能与 5 位数据位组合，当前数据位为 {DataBits}。", nameof(StopBits));
        }

        if (StopBits is StopBits.None)
        {
            throw new ArgumentException("停止位不能为 None。", nameof(StopBits));
        }
    }

    /// <summary>复制一份，避免界面直接改动到已连接会话使用的实例。</summary>
    public SerialConnectionSettings Clone() => (SerialConnectionSettings)MemberwiseClone();

    /// <inheritdoc />
    public override string ToString() =>
        $"{PortName} {BaudRate},{DataBits},{Parity},{StopBits} (从站 {SlaveAddress})";
}