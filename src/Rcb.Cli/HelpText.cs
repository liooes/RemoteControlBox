namespace Rcb.Cli;

/// <summary>命令行的帮助文本（单独放一处，方便与 README 对齐）。</summary>
internal static class HelpText
{
    internal const string Body = """
        远控盒调试工具 · 命令行版

        用法
          rcb <命令> [选项]

        命令
          ports                 列出本机串口
          read                  读一次电压 / 电流 / 运行状态
          monitor               持续读数，Ctrl+C 退出
          set                   写设定电压 / 电流 / 软启动时间
          start | stop          启动 / 停止输出
          mode                  切换稳压 / 稳流
          demo                  用内置模拟设备跑一遍自检脚本

        连接选项
          --port COM4           串口号（真实设备必填）
          --baud 9600           波特率，默认 9600
          --databits 8          数据位 5~8，默认 8
          --parity None         校验位 None / Even / Odd，默认 None
          --stopbits Two        停止位 One / Two，默认 Two（原设备为 2 位停止位）
          --addr 1              从站地址 1~247，默认 1
          --timeout 500         单帧超时（毫秒），默认 500
          --retries 2           失败重试次数，默认 2
          --rated-voltage 12    额定电压（V），默认 12
          --rated-current 1000  额定电流（A），默认 1000
          --standard-coil       线圈数据字改用标准 Modbus 写法（默认沿用固件的非标准约定）
          --demo                使用内置模拟设备，不需要串口和硬件
          --verbose             把逐帧十六进制收发写进日志

        输出选项
          --json                输出 JSON；monitor 为每行一个 JSON 对象，便于脚本消费
          --count N             monitor 的采样次数，0 表示一直采到 Ctrl+C；demo 默认 3 次
          --interval 200        monitor / demo 的采样周期（毫秒）

        示例
          rcb ports
          rcb read --port COM4
          rcb monitor --port COM4 --interval 500
          rcb set --port COM4 --voltage 6 --current 250 --soft-start 10
          rcb start --port COM4
          rcb demo --count 5

        退出码
          0 成功   2 参数错误   3 串口打不开   4 通讯失败（超时 / CRC）
          5 设备异常应答   6 本地 IO 错误   130 被 Ctrl+C 中断

        日志：%LOCALAPPDATA%\Rcb\logs\rcb-日期.log
        """;

    internal static void Write(TextWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteLine(Body);
    }
}