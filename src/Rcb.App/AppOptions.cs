namespace Rcb.App;

/// <summary>启动参数。</summary>
/// <param name="DemoMode">
/// 演示模式：不打开真实串口，直接连接内置的设备模拟器。
/// 用于没有硬件时演示界面、培训现场人员，或排查"界面不响应"到底是软件还是接线问题。
/// </param>
public sealed record AppOptions(bool DemoMode)
{
    /// <summary>从命令行参数解析。</summary>
    public static AppOptions Parse(IReadOnlyList<string> args) =>
        new(args.Any(arg => string.Equals(arg, "--demo", StringComparison.OrdinalIgnoreCase)));
}