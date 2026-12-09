using System.Globalization;
using System.Text.Json;

namespace Rcb.Cli.Tests;

/// <summary>
/// 命令端到端测试：全部跑在内置模拟设备上（--demo），因此不依赖串口和硬件。
/// </summary>
public sealed class CliRunnerTests
{
    private static readonly string[] ExpectedCommands = ["ports", "read", "monitor", "set", "start", "stop", "mode", "demo"];

    [Fact]
    public async Task NoArguments_PrintsHelpAndSucceeds()
    {
        var (exitCode, stdout, _) = await RunAsync();

        Assert.Equal(0, exitCode);
        Assert.Contains("用法", stdout, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Help_ListsEveryCommand()
    {
        var (exitCode, stdout, _) = await RunAsync("--help");

        Assert.Equal(0, exitCode);
        foreach (var command in ExpectedCommands)
        {
            Assert.Contains(command, stdout, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task Version_PrintsVersionLine()
    {
        var (exitCode, stdout, _) = await RunAsync("--version");

        Assert.Equal(0, exitCode);
        Assert.StartsWith("rcb ", stdout, StringComparison.Ordinal);
    }

    [Fact]
    public async Task UnknownCommand_ReturnsUsageExitCode()
    {
        var (exitCode, stdout, stderr) = await RunAsync("frobnicate");

        Assert.Equal(2, exitCode);
        Assert.Empty(stdout);
        Assert.Contains("未知命令", stderr, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReadWithoutPort_ReturnsUsageExitCode()
    {
        var (exitCode, _, stderr) = await RunAsync("read");

        Assert.Equal(2, exitCode);
        Assert.Contains("--port", stderr, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Ports_Succeeds()
    {
        var (exitCode, stdout, _) = await RunAsync("ports");

        Assert.Equal(0, exitCode);
        Assert.False(string.IsNullOrWhiteSpace(stdout));
    }

    [Fact]
    public async Task PortsWithJson_EmitsJsonArray()
    {
        var (exitCode, stdout, _) = await RunAsync("ports", "--json");

        Assert.Equal(0, exitCode);
        using var document = JsonDocument.Parse(stdout);
        Assert.Equal(JsonValueKind.Array, document.RootElement.ValueKind);
    }

    [Fact]
    public async Task ReadInDemoMode_ReportsZeroOutputWhenStopped()
    {
        var (exitCode, stdout, _) = await RunAsync("read", "--demo", "--json");

        Assert.Equal(0, exitCode);
        using var document = JsonDocument.Parse(stdout);
        var root = document.RootElement;
        Assert.True(root.GetProperty("ok").GetBoolean());
        Assert.Equal(0d, root.GetProperty("voltage").GetDouble());
        Assert.Equal(0d, root.GetProperty("current").GetDouble());
        Assert.False(root.GetProperty("running").GetBoolean());
        Assert.Equal("模拟设备", root.GetProperty("device").GetString());
    }

    [Fact]
    public async Task ReadInDemoMode_PrintsHumanReadableBlock()
    {
        var (exitCode, stdout, _) = await RunAsync("read", "--demo");

        Assert.Equal(0, exitCode);
        Assert.Contains("电压", stdout, StringComparison.Ordinal);
        Assert.Contains("状态  停止", stdout, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SetInDemoMode_WritesAllThreeValues()
    {
        var (exitCode, stdout, _) = await RunAsync(
            "set", "--demo", "--voltage", "6", "--current", "250", "--soft-start", "10");

        Assert.Equal(0, exitCode);
        Assert.Contains("6.0 V", stdout, StringComparison.Ordinal);
        Assert.Contains("250.0 A", stdout, StringComparison.Ordinal);
        Assert.Contains("10 s", stdout, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SetAboveRatedValue_ReturnsUsageExitCode()
    {
        // 默认额定电压 12 V，写 99 V 应在换算层直接失败，而不是发出非法帧
        var (exitCode, _, stderr) = await RunAsync("set", "--demo", "--voltage", "99");

        Assert.Equal(2, exitCode);
        Assert.Contains("越界", stderr, StringComparison.Ordinal);
    }

    [Fact]
    public async Task StartInDemoMode_Succeeds()
    {
        var (exitCode, stdout, _) = await RunAsync("start", "--demo");

        Assert.Equal(0, exitCode);
        Assert.Contains("启动", stdout, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ModeInDemoMode_SwitchesToCurrent()
    {
        var (exitCode, stdout, _) = await RunAsync("mode", "--demo", "--mode", "current");

        Assert.Equal(0, exitCode);
        Assert.Contains("稳流", stdout, StringComparison.Ordinal);
    }

    [Fact]
    public async Task MonitorWithCount_EmitsOneLinePerSample()
    {
        var (exitCode, stdout, _) = await RunAsync("monitor", "--demo", "--count", "2", "--interval", "20");

        Assert.Equal(0, exitCode);

        var sampleLines = stdout
            .Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Count(line => line.Contains('A') && line.Contains('V'));

        Assert.Equal(2, sampleLines);
    }

    [Fact]
    public async Task MonitorWithJson_EmitsOneJsonObjectPerLine()
    {
        var (exitCode, stdout, _) = await RunAsync("monitor", "--demo", "--count", "3", "--interval", "20", "--json");

        Assert.Equal(0, exitCode);

        var lines = stdout.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(3, lines.Length);

        foreach (var line in lines)
        {
            using var document = JsonDocument.Parse(line);
            Assert.True(document.RootElement.GetProperty("ok").GetBoolean());
        }
    }

    [Fact]
    public async Task SelfCheck_PassesAgainstSimulator()
    {
        var (exitCode, stdout, _) = await RunAsync("demo", "--count", "2", "--interval", "20");

        Assert.Equal(0, exitCode);
        Assert.Contains("自检通过", stdout, StringComparison.Ordinal);
        Assert.DoesNotContain("[失败]", stdout, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SelfCheckWithJson_ReportsEveryCheckOk()
    {
        var (exitCode, stdout, _) = await RunAsync("demo", "--count", "1", "--interval", "20", "--json");

        Assert.Equal(0, exitCode);
        using var document = JsonDocument.Parse(stdout);
        var root = document.RootElement;
        Assert.True(root.GetProperty("ok").GetBoolean());

        foreach (var check in root.GetProperty("checks").EnumerateArray())
        {
            Assert.True(check.GetProperty("ok").GetBoolean());
        }
    }

    [Fact]
    public async Task Cancellation_ReturnsCanceledExitCode()
    {
        using var cancellation = new CancellationTokenSource();
        var stdout = new StringWriter(new System.Text.StringBuilder(), CultureInfo.InvariantCulture);
        var stderr = new StringWriter(new System.Text.StringBuilder(), CultureInfo.InvariantCulture);
        var runner = new CliRunner(stdout, stderr, interactive: false);

        await cancellation.CancelAsync();
        var exitCode = await runner.RunAsync(["monitor", "--demo", "--interval", "20"], cancellation.Token);

        Assert.Equal(130, exitCode);
    }

    private static async Task<(int ExitCode, string Stdout, string Stderr)> RunAsync(params string[] arguments)
    {
        var stdout = new StringWriter(new System.Text.StringBuilder(), CultureInfo.InvariantCulture);
        var stderr = new StringWriter(new System.Text.StringBuilder(), CultureInfo.InvariantCulture);
        var runner = new CliRunner(stdout, stderr, interactive: false);

        var exitCode = await runner.RunAsync(arguments);

        return (exitCode, stdout.ToString(), stderr.ToString());
    }
}