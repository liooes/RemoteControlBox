using System.IO.Ports;
using System.Text.RegularExpressions;

namespace Rcb.Serial;

/// <summary>串口枚举辅助类。</summary>
public static partial class SerialPortCatalog
{
    /// <summary>列出本机可用串口，按数字后缀自然排序（COM2 排在 COM10 前面）。</summary>
    public static IReadOnlyList<string> GetPortNames()
    {
        var names = SerialPort.GetPortNames();
        if (names.Length == 0)
        {
            return [];
        }

        return names
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(PortNumber)
            .ThenBy(name => name, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    /// <summary>给常用波特率一个默认清单（原版的 "43000" 是笔误，实际不存在该档位）。</summary>
    public static IReadOnlyList<int> CommonBaudRates { get; } = [4800, 9600, 19200, 38400, 57600, 115200];

    private static int PortNumber(string name)
    {
        var match = ComNumberPattern().Match(name);
        return match.Success && int.TryParse(match.Groups[1].Value, out var number) ? number : int.MaxValue;
    }

    [GeneratedRegex(@"^COM(\d+)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ComNumberPattern();
}