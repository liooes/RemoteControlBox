using System.Globalization;
using System.IO.Ports;
using Rcb.Core.Devices;
using Rcb.Core.Protocol;

namespace Rcb.Cli;

/// <summary>命令行的退出码约定，脚本可据此判断失败类型。</summary>
public enum ExitCode
{
    /// <summary>成功。</summary>
    Ok = 0,

    /// <summary>参数错误：命令不存在、参数缺失、取值越界。</summary>
    Usage = 2,

    /// <summary>串口打不开或被占用。</summary>
    Connection = 3,

    /// <summary>通讯超时、CRC 错误、帧结构不符。</summary>
    Protocol = 4,

    /// <summary>设备返回异常应答（非法地址/非法数据值等）。</summary>
    Device = 5,

    /// <summary>本地 IO 错误（写日志失败、串口设备被拔出等）。</summary>
    Io = 6,

    /// <summary>被 Ctrl+C 中断。</summary>
    Canceled = 130,
}

/// <summary>
/// 命令行参数。手写解析而不是引第三方解析库：这里的参数面很小，
/// 手写可以完全控制中文错误信息与退出码，也不会因为解析库升级改变行为。
/// </summary>
public sealed class CommandLineOptions
{
    /// <summary>子命令，`--help`、`--version` 也会被映射为伪命令。</summary>
    public string Command { get; private set; } = string.Empty;

    /// <summary>输出 JSON（便于脚本解析）。</summary>
    public bool Json { get; private set; }

    /// <summary>输出调试细节（逐帧收发会写进日志文件）。</summary>
    public bool Verbose { get; private set; }

    /// <summary>使用内置模拟设备，不打开真实串口。</summary>
    public bool Demo { get; private set; }

    /// <summary>线圈数据字改用标准 Modbus 约定（默认沿用固件的非标准约定）。</summary>
    public bool StandardCoil { get; private set; }

    /// <summary>串口号，例如 COM4。</summary>
    public string? PortName { get; private set; }

    /// <summary>波特率。</summary>
    public int BaudRate { get; private set; } = 9600;

    /// <summary>校验位。</summary>
    public Parity Parity { get; private set; } = Parity.None;

    /// <summary>数据位。</summary>
    public int DataBits { get; private set; } = 8;

    /// <summary>停止位。</summary>
    public StopBits StopBits { get; private set; } = StopBits.Two;

    /// <summary>从站地址。</summary>
    public byte SlaveAddress { get; private set; } = 1;

    /// <summary>单帧超时（毫秒）。</summary>
    public int TimeoutMilliseconds { get; private set; } = 500;

    /// <summary>失败重试次数。</summary>
    public int Retries { get; private set; } = 2;

    /// <summary>额定电压（V），用于原始值换算。</summary>
    public double RatedVoltage { get; private set; } = 12;

    /// <summary>额定电流（A），用于原始值换算。</summary>
    public double RatedCurrent { get; private set; } = 1000;

    /// <summary>设定电压（V）。</summary>
    public double? Voltage { get; private set; }

    /// <summary>设定电流（A）。</summary>
    public double? Current { get; private set; }

    /// <summary>软启动时间（秒）。</summary>
    public int? SoftStartSeconds { get; private set; }

    /// <summary>要切换到的模式。</summary>
    public RegulationMode? Mode { get; private set; }

    /// <summary>轮询周期（毫秒）。</summary>
    public int IntervalMilliseconds { get; private set; } = 200;

    /// <summary>采样次数，0 表示一直采到 Ctrl+C。</summary>
    public int Count { get; private set; }

    /// <summary>解析命令行。失败时 <paramref name="error"/> 给出中文原因。</summary>
    public static bool TryParse(string[] args, out CommandLineOptions options, out string? error)
    {
        ArgumentNullException.ThrowIfNull(args);

        var parsed = new CommandLineOptions();
        options = parsed;
        error = null;

        if (args.Length == 0)
        {
            parsed.Command = "help";
            return true;
        }

        var head = args[0];
        if (head is "-h" or "--help" or "help")
        {
            parsed.Command = "help";
            return true;
        }

        if (head is "-V" or "--version" or "version")
        {
            parsed.Command = "version";
            return true;
        }

        parsed.Command = head;

        for (var index = 1; index < args.Length; index++)
        {
            var token = args[index];
            switch (token)
            {
                case "--json":
                    parsed.Json = true;
                    break;

                case "--verbose":
                case "-v":
                    parsed.Verbose = true;
                    break;

                case "--demo":
                    parsed.Demo = true;
                    break;

                case "--standard-coil":
                    parsed.StandardCoil = true;
                    break;

                case "--port":
                    if (!TryTakeValue(args, ref index, out var port, out error))
                    {
                        return false;
                    }

                    parsed.PortName = port;
                    break;

                case "--baud":
                    if (!TryTakeInt(args, ref index, out var baud, out error))
                    {
                        return false;
                    }

                    parsed.BaudRate = baud;
                    break;

                case "--databits":
                    if (!TryTakeInt(args, ref index, out var dataBits, out error))
                    {
                        return false;
                    }

                    parsed.DataBits = dataBits;
                    break;

                case "--parity":
                    if (!TryTakeValue(args, ref index, out var parity, out error))
                    {
                        return false;
                    }

                    if (!Enum.TryParse<Parity>(parity, ignoreCase: true, out var parityValue))
                    {
                        error = $"--parity 的取值必须是 None / Odd / Even / Mark / Space，收到：{parity}";
                        return false;
                    }

                    parsed.Parity = parityValue;
                    break;

                case "--stopbits":
                    if (!TryTakeValue(args, ref index, out var stopBits, out error))
                    {
                        return false;
                    }

                    if (!Enum.TryParse<StopBits>(stopBits, ignoreCase: true, out var stopBitsValue))
                    {
                        error = $"--stopbits 的取值必须是 One / Two / OnePointFive，收到：{stopBits}";
                        return false;
                    }

                    parsed.StopBits = stopBitsValue;
                    break;

                case "--addr":
                    if (!TryTakeInt(args, ref index, out var address, out error))
                    {
                        return false;
                    }

                    if (address is < RcbMap.MinSlaveAddress or > RcbMap.MaxSlaveAddress)
                    {
                        error = $"--addr 必须在 {RcbMap.MinSlaveAddress}~{RcbMap.MaxSlaveAddress} 之间，收到：{address}";
                        return false;
                    }

                    parsed.SlaveAddress = (byte)address;
                    break;

                case "--timeout":
                    if (!TryTakeInt(args, ref index, out var timeout, out error))
                    {
                        return false;
                    }

                    parsed.TimeoutMilliseconds = timeout;
                    break;

                case "--retries":
                    if (!TryTakeInt(args, ref index, out var retries, out error))
                    {
                        return false;
                    }

                    parsed.Retries = retries;
                    break;

                case "--rated-voltage":
                    if (!TryTakeDouble(args, ref index, out var ratedVoltage, out error))
                    {
                        return false;
                    }

                    parsed.RatedVoltage = ratedVoltage;
                    break;

                case "--rated-current":
                    if (!TryTakeDouble(args, ref index, out var ratedCurrent, out error))
                    {
                        return false;
                    }

                    parsed.RatedCurrent = ratedCurrent;
                    break;

                case "--voltage":
                    if (!TryTakeDouble(args, ref index, out var voltage, out error))
                    {
                        return false;
                    }

                    parsed.Voltage = voltage;
                    break;

                case "--current":
                    if (!TryTakeDouble(args, ref index, out var current, out error))
                    {
                        return false;
                    }

                    parsed.Current = current;
                    break;

                case "--soft-start":
                    if (!TryTakeInt(args, ref index, out var softStart, out error))
                    {
                        return false;
                    }

                    parsed.SoftStartSeconds = softStart;
                    break;

                case "--mode":
                    if (!TryTakeValue(args, ref index, out var mode, out error))
                    {
                        return false;
                    }

                    if (!TryParseMode(mode, out var modeValue))
                    {
                        error = $"--mode 的取值必须是 voltage 或 current，收到：{mode}";
                        return false;
                    }

                    parsed.Mode = modeValue;
                    break;

                case "--interval":
                    if (!TryTakeInt(args, ref index, out var interval, out error))
                    {
                        return false;
                    }

                    parsed.IntervalMilliseconds = interval;
                    break;

                case "--count":
                    if (!TryTakeInt(args, ref index, out var count, out error))
                    {
                        return false;
                    }

                    parsed.Count = count;
                    break;

                default:
                    error = $"未知参数：{token}。用 rcb --help 查看可用参数。";
                    return false;
            }
        }

        return parsed.ValidateCommand(out error);
    }

    private static bool TryParseMode(string text, out RegulationMode mode)
    {
        switch (text.ToLowerInvariant())
        {
            case "voltage":
            case "cv":
            case "稳压":
                mode = RegulationMode.Voltage;
                return true;
            case "current":
            case "cc":
            case "稳流":
                mode = RegulationMode.Current;
                return true;
            default:
                mode = default;
                return false;
        }
    }

    private static bool TryTakeValue(string[] args, ref int index, out string value, out string? error)
    {
        if (index + 1 >= args.Length)
        {
            value = string.Empty;
            error = $"参数 {args[index]} 需要一个取值。";
            return false;
        }

        index++;
        value = args[index];
        error = null;
        return true;
    }

    private static bool TryTakeInt(string[] args, ref int index, out int value, out string? error)
    {
        var name = args[index];
        if (!TryTakeValue(args, ref index, out var text, out error))
        {
            value = 0;
            return false;
        }

        if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out value))
        {
            error = $"参数 {name} 需要一个整数，收到：{text}";
            return false;
        }

        error = null;
        return true;
    }

    private static bool TryTakeDouble(string[] args, ref int index, out double value, out string? error)
    {
        var name = args[index];
        if (!TryTakeValue(args, ref index, out var text, out error))
        {
            value = 0;
            return false;
        }

        if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value) || !double.IsFinite(value))
        {
            error = $"参数 {name} 需要一个数字（小数点用 . ），收到：{text}";
            return false;
        }

        error = null;
        return true;
    }

    /// <summary>命令与命令专属参数的合法性检查，越早失败越好。</summary>
    private bool ValidateCommand(out string? error)
    {
        error = null;

        switch (Command)
        {
            case "ports":
                return true;

            case "version":
                return true;

            case "read":
            case "monitor":
            case "start":
            case "stop":
            case "set":
            case "mode":
            case "demo":
                break;

            default:
                error = $"未知命令：{Command}。可用命令：ports / read / monitor / set / start / stop / mode / demo。";
                return false;
        }

        if (!Demo && string.IsNullOrWhiteSpace(PortName) && Command != "demo")
        {
            error = "缺少 --port（例如 --port COM4）。不确定串口号时先执行 rcb ports。";
            return false;
        }

        if (BaudRate <= 0)
        {
            error = $"--baud 必须大于 0，收到：{BaudRate}";
            return false;
        }

        if (DataBits is < 5 or > 8)
        {
            error = $"--databits 必须在 5~8 之间，收到：{DataBits}";
            return false;
        }

        if (TimeoutMilliseconds <= 0)
        {
            error = $"--timeout 必须大于 0，收到：{TimeoutMilliseconds}";
            return false;
        }

        if (Retries < 0)
        {
            error = $"--retries 不能为负数，收到：{Retries}";
            return false;
        }

        if (IntervalMilliseconds < 20)
        {
            error = $"--interval 不能小于 20 ms（再快设备也来不及应答），收到：{IntervalMilliseconds}";
            return false;
        }

        if (Count < 0)
        {
            error = $"--count 不能为负数，收到：{Count}";
            return false;
        }

        if (RatedVoltage <= 0 || RatedCurrent <= 0)
        {
            error = "--rated-voltage 与 --rated-current 必须大于 0。";
            return false;
        }

        if (Command == "set" && Voltage is null && Current is null && SoftStartSeconds is null)
        {
            error = "set 至少需要给出 --voltage、--current、--soft-start 中的一个。";
            return false;
        }

        if (Command == "mode" && Mode is null)
        {
            error = "mode 需要 --mode voltage 或 --mode current。";
            return false;
        }

        if (SoftStartSeconds is < 0 or > RcbMap.MaxSoftStartSeconds)
        {
            error = $"--soft-start（软启动秒数）必须在 0~{RcbMap.MaxSoftStartSeconds} 秒之间，收到：{SoftStartSeconds}";
            return false;
        }

        if (Voltage is < 0)
        {
            error = $"--voltage 不能为负数，收到：{Voltage}";
            return false;
        }

        if (Current is < 0)
        {
            error = $"--current 不能为负数，收到：{Current}";
            return false;
        }

        return true;
    }
}