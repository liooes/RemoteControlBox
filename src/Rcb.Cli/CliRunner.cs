using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Rcb.Core.Devices;
using Rcb.Core.Protocol;
using Rcb.Serial;

namespace Rcb.Cli;

/// <summary>
/// 命令行的全部逻辑。刻意与 <see cref="Program"/> 分开，让输出流可注入，从而能被单元测试直接驱动。
/// </summary>
public sealed class CliRunner
{
    private static readonly JsonSerializerOptions IndentedJson = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private static readonly JsonSerializerOptions CompactJson = new()
    {
        WriteIndented = false,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private readonly TextWriter _out;
    private readonly TextWriter _err;
    private readonly bool _interactive;
    private readonly ILoggerFactory _loggerFactory;
    private readonly ILogger<CliRunner> _logger;

    /// <summary>创建执行器。</summary>
    /// <param name="stdout">标准输出，默认 <see cref="Console.Out"/>。</param>
    /// <param name="stderr">标准错误，默认 <see cref="Console.Error"/>。</param>
    /// <param name="interactive">是否允许原地刷新一行；默认由输出是否被重定向决定。</param>
    /// <param name="loggerFactory">日志工厂，默认丢弃。</param>
    public CliRunner(
        TextWriter? stdout = null,
        TextWriter? stderr = null,
        bool? interactive = null,
        ILoggerFactory? loggerFactory = null)
    {
        _out = stdout ?? Console.Out;
        _err = stderr ?? Console.Error;
        _interactive = interactive ?? !Console.IsOutputRedirected;
        _loggerFactory = loggerFactory ?? NullLoggerFactory.Instance;
        _logger = _loggerFactory.CreateLogger<CliRunner>();
    }

    /// <summary>执行一条命令，返回进程退出码。</summary>
    public async Task<int> RunAsync(string[] args, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(args);

        if (!CommandLineOptions.TryParse(args, out var options, out var parseError))
        {
            _err.WriteLine($"参数错误：{parseError}");
            _err.WriteLine("执行 rcb --help 查看用法。");
            return (int)ExitCode.Usage;
        }

        if (options.Command == "help")
        {
            HelpText.Write(_out);
            return (int)ExitCode.Ok;
        }

        if (options.Command == "version")
        {
            _out.WriteLine($"rcb {Version}");
            return (int)ExitCode.Ok;
        }

        try
        {
            return options.Command switch
            {
                "ports" => RunPorts(options),
                "read" => await ReadOnceAsync(options, cancellationToken).ConfigureAwait(false),
                "monitor" => await MonitorAsync(options, cancellationToken).ConfigureAwait(false),
                "set" => await WriteSetpointsAsync(options, cancellationToken).ConfigureAwait(false),
                "start" => await SetRunStateAsync(options, true, cancellationToken).ConfigureAwait(false),
                "stop" => await SetRunStateAsync(options, false, cancellationToken).ConfigureAwait(false),
                "mode" => await SetModeAsync(options, cancellationToken).ConfigureAwait(false),
                "demo" => await RunSelfCheckAsync(options, cancellationToken).ConfigureAwait(false),
                _ => (int)ExitCode.Usage,
            };
        }
        catch (OperationCanceledException)
        {
            if (!options.Json)
            {
                _err.WriteLine();
                _err.WriteLine("已取消。");
            }

            return (int)ExitCode.Canceled;
        }
        catch (RcbConnectionException ex)
        {
            _logger.LogError(ex, "串口不可用");
            _err.WriteLine($"串口不可用：{ex.Message}");
            _err.WriteLine("检查：串口号是否正确（rcb ports 可列出）、是否被其它程序占用、驱动是否装好。");
            return (int)ExitCode.Connection;
        }
        catch (RcbTimeoutException ex)
        {
            _logger.LogError(ex, "通讯超时");
            _err.WriteLine($"通讯超时：{ex.Message}");
            _err.WriteLine("检查：波特率是否为 9600、A/B 线是否接反、从站地址是否与设备一致（--addr）。");
            return (int)ExitCode.Protocol;
        }
        catch (RcbCrcException ex)
        {
            _logger.LogError(ex, "CRC 校验失败");
            _err.WriteLine($"CRC 校验失败：{ex.Message}");
            _err.WriteLine("多为线缆干扰、接地不良或波特率不匹配。");
            return (int)ExitCode.Protocol;
        }
        catch (RcbFrameException ex)
        {
            _logger.LogError(ex, "应答帧结构不符");
            _err.WriteLine($"应答格式不符：{ex.Message}");
            _err.WriteLine("对方可能不是远控盒，或固件版本与 docs/PROTOCOL.md 不一致。");
            return (int)ExitCode.Protocol;
        }
        catch (RcbDeviceException ex)
        {
            _logger.LogError(ex, "设备返回异常应答");
            _err.WriteLine($"设备拒绝执行：{ex.Message}");
            return (int)ExitCode.Device;
        }
        catch (ArgumentOutOfRangeException ex)
        {
            _err.WriteLine($"取值越界：{ex.Message}");
            return (int)ExitCode.Usage;
        }
        catch (IOException ex)
        {
            _logger.LogError(ex, "本地 IO 错误");
            _err.WriteLine($"本地 IO 错误：{ex.Message}");
            return (int)ExitCode.Io;
        }
    }

    /// <summary>当前程序版本（取自程序集）。</summary>
    public static string Version =>
        typeof(CliRunner).Assembly.GetName().Version is { } version
            ? string.Create(CultureInfo.InvariantCulture, $"{version.Major}.{version.Minor}.{version.Build}")
            : "0.0.0";

    private int RunPorts(CommandLineOptions options)
    {
        var ports = SerialPortCatalog.GetPortNames();

        if (options.Json)
        {
            WriteJson(ports, indented: true);
            return (int)ExitCode.Ok;
        }

        if (ports.Count == 0)
        {
            _out.WriteLine("未检测到串口。请确认 USB 转串口线已插好、驱动已安装。");
            return (int)ExitCode.Ok;
        }

        _out.WriteLine(string.Create(CultureInfo.InvariantCulture, $"检测到 {ports.Count} 个串口："));
        foreach (var port in ports)
        {
            _out.WriteLine($"  {port}");
        }

        return (int)ExitCode.Ok;
    }

    private async Task<int> ReadOnceAsync(CommandLineOptions options, CancellationToken cancellationToken)
    {
        await using var session = await OpenAsync(options, cancellationToken).ConfigureAwait(false);
        var snapshot = await session.Client.ReadSnapshotAsync(cancellationToken).ConfigureAwait(false);

        if (options.Json)
        {
            WriteJson(ToPayload(session.Label, options, snapshot), indented: true);
        }
        else
        {
            WriteSnapshotText(session.Label, options, snapshot);
        }

        return (int)ExitCode.Ok;
    }

    private async Task<int> MonitorAsync(CommandLineOptions options, CancellationToken cancellationToken)
    {
        await using var session = await OpenAsync(options, cancellationToken).ConfigureAwait(false);

        if (!options.Json)
        {
            _out.WriteLine($"监视 {session.Label}（从站 {options.SlaveAddress}）· 周期 {options.IntervalMilliseconds} ms · Ctrl+C 退出");
        }

        var index = 0;
        while (options.Count == 0 || index < options.Count)
        {
            index++;
            var snapshot = await session.Client.ReadSnapshotAsync(cancellationToken).ConfigureAwait(false);

            if (options.Json)
            {
                WriteJson(ToPayload(session.Label, options, snapshot), indented: false);
            }
            else
            {
                WriteSampleLine(snapshot, rewrite: _interactive);
            }

            if (options.Count != 0 && index >= options.Count)
            {
                break;
            }

            await Task.Delay(options.IntervalMilliseconds, cancellationToken).ConfigureAwait(false);
        }

        if (!options.Json && _interactive)
        {
            _out.WriteLine();
        }

        return (int)ExitCode.Ok;
    }

    private async Task<int> WriteSetpointsAsync(CommandLineOptions options, CancellationToken cancellationToken)
    {
        await using var session = await OpenAsync(options, cancellationToken).ConfigureAwait(false);

        if (options.Voltage is { } voltage)
        {
            await session.Client.WriteVoltageAsync(voltage, cancellationToken).ConfigureAwait(false);
        }

        if (options.Current is { } current)
        {
            await session.Client.WriteCurrentAsync(current, cancellationToken).ConfigureAwait(false);
        }

        if (options.SoftStartSeconds is { } softStart)
        {
            await session.Client.WriteSoftStartAsync(softStart, cancellationToken).ConfigureAwait(false);
        }

        if (options.Json)
        {
            WriteJson(
                new
                {
                    ok = true,
                    device = session.Label,
                    slaveAddress = options.SlaveAddress,
                    applied = new
                    {
                        voltage = options.Voltage,
                        current = options.Current,
                        softStartSeconds = options.SoftStartSeconds,
                    },
                },
                indented: true);
            return (int)ExitCode.Ok;
        }

        var parts = new List<string>(3);
        if (options.Voltage is { } v)
        {
            parts.Add(string.Create(CultureInfo.InvariantCulture, $"电压 {v:F1} V"));
        }

        if (options.Current is { } c)
        {
            parts.Add(string.Create(CultureInfo.InvariantCulture, $"电流 {c:F1} A"));
        }

        if (options.SoftStartSeconds is { } s)
        {
            parts.Add(string.Create(CultureInfo.InvariantCulture, $"软启动 {s} s"));
        }

        _out.WriteLine($"已写入 {session.Label}：{string.Join("、", parts)}。");
        return (int)ExitCode.Ok;
    }

    private async Task<int> SetRunStateAsync(
        CommandLineOptions options,
        bool start,
        CancellationToken cancellationToken)
    {
        await using var session = await OpenAsync(options, cancellationToken).ConfigureAwait(false);

        if (start)
        {
            await session.Client.StartAsync(cancellationToken).ConfigureAwait(false);
        }
        else
        {
            await session.Client.StopAsync(cancellationToken).ConfigureAwait(false);
        }

        var action = start ? "启动" : "停止";
        if (options.Json)
        {
            WriteJson(new { ok = true, device = session.Label, command = start ? "start" : "stop" }, indented: true);
        }
        else
        {
            _out.WriteLine($"已向 {session.Label} 发送{action}命令。");
        }

        return (int)ExitCode.Ok;
    }

    private async Task<int> SetModeAsync(CommandLineOptions options, CancellationToken cancellationToken)
    {
        var mode = options.Mode ?? RegulationMode.Voltage;
        await using var session = await OpenAsync(options, cancellationToken).ConfigureAwait(false);
        await session.Client.SetRegulationModeAsync(mode, cancellationToken).ConfigureAwait(false);

        var text = mode == RegulationMode.Voltage ? "稳压" : "稳流";
        if (options.Json)
        {
            WriteJson(new { ok = true, device = session.Label, mode = mode.ToString() }, indented: true);
        }
        else
        {
            _out.WriteLine($"已将 {session.Label} 切换到{text}模式。");
        }

        return (int)ExitCode.Ok;
    }

    /// <summary>
    /// 无硬件自检：连模拟设备 → 校验初始状态 → 写设定值 → 启动 → 采样 → 停止，全流程断言。
    /// 产线可以拿它做"上位机 + 通讯链路"的快速体检，失败时退出码非 0。
    /// </summary>
    private async Task<int> RunSelfCheckAsync(CommandLineOptions options, CancellationToken cancellationToken)
    {
        var voltage = options.Voltage ?? 6;
        var current = options.Current ?? 250;
        var softStart = options.SoftStartSeconds ?? 10;
        var samples = options.Count == 0 ? 3 : options.Count;

        var checks = new List<CheckPayload>(6);
        var snapshots = new List<RcbSnapshot>(samples);

        await using var session = await OpenAsync(options, cancellationToken).ConfigureAwait(false);

        if (!options.Json)
        {
            _out.WriteLine($"自检开始：{session.Label}（从站 {options.SlaveAddress}）");
        }

        checks.Add(new CheckPayload("打开通道", true, session.Label));

        var initial = await session.Client.ReadSnapshotAsync(cancellationToken).ConfigureAwait(false);
        checks.Add(new CheckPayload(
            "初始状态为停止且读数为 0",
            !initial.IsRunning && initial.Voltage == 0 && initial.Current == 0,
            Describe(initial)));

        await session.Client.WriteSetpointsAsync(voltage, current, softStart, cancellationToken)
            .ConfigureAwait(false);
        checks.Add(new CheckPayload(
            "写入设定值",
            true,
            string.Create(CultureInfo.InvariantCulture, $"{voltage:F1} V / {current:F1} A / {softStart} s")));

        await session.Client.StartAsync(cancellationToken).ConfigureAwait(false);
        var running = await session.Client.ReadSnapshotAsync(cancellationToken).ConfigureAwait(false);
        checks.Add(new CheckPayload(
            "启动后进入运行状态",
            running.IsRunning && running.Voltage > 0,
            Describe(running)));

        for (var index = 0; index < samples; index++)
        {
            var sample = await session.Client.ReadSnapshotAsync(cancellationToken).ConfigureAwait(false);
            snapshots.Add(sample);
            if (!options.Json)
            {
                WriteSampleLine(sample, rewrite: false);
            }

            if (index < samples - 1)
            {
                await Task.Delay(options.IntervalMilliseconds, cancellationToken).ConfigureAwait(false);
            }
        }

        checks.Add(new CheckPayload("连续采样", snapshots.Count == samples, $"{snapshots.Count} 次"));

        await session.Client.StopAsync(cancellationToken).ConfigureAwait(false);
        var stopped = await session.Client.ReadSnapshotAsync(cancellationToken).ConfigureAwait(false);
        checks.Add(new CheckPayload("停止后回到停止状态", !stopped.IsRunning, Describe(stopped)));

        var failed = checks.Count(check => !check.Ok);

        if (options.Json)
        {
            WriteJson(
                new
                {
                    ok = failed == 0,
                    device = session.Label,
                    checks,
                    samples = snapshots.Count,
                },
                indented: true);
        }
        else
        {
            _out.WriteLine();
            foreach (var check in checks)
            {
                var mark = check.Ok ? "[通过]" : "[失败]";
                _out.WriteLine($"{mark} {check.Name}{(check.Detail is null ? string.Empty : $"：{check.Detail}")}");
            }

            _out.WriteLine();
            _out.WriteLine(failed == 0
                ? $"自检通过：{checks.Count} 项全部符合预期。"
                : $"自检失败：{failed}/{checks.Count} 项不符合预期。");
        }

        return failed == 0 ? (int)ExitCode.Ok : (int)ExitCode.Protocol;
    }

    private async Task<Session> OpenAsync(CommandLineOptions options, CancellationToken cancellationToken)
    {
        var simulate = options.Demo || options.Command == "demo";
        var useLegacyCoilPayload = !options.StandardCoil;

        var clientOptions = new RcbClientOptions
        {
            SlaveAddress = options.SlaveAddress,
            Timeout = TimeSpan.FromMilliseconds(options.TimeoutMilliseconds),
            Retries = options.Retries,
            RatedVoltage = options.RatedVoltage,
            RatedCurrent = options.RatedCurrent,
            UseLegacyCoilPayload = useLegacyCoilPayload,
        };

        IRcbTransport transport;
        string label;

        if (simulate)
        {
            transport = new RcbDeviceSimulator(options.SlaveAddress, addRipple: true, useLegacyCoilPayload: useLegacyCoilPayload);
            label = "模拟设备";
        }
        else
        {
            var settings = new SerialConnectionSettings
            {
                PortName = options.PortName ?? string.Empty,
                BaudRate = options.BaudRate,
                DataBits = options.DataBits,
                Parity = options.Parity,
                StopBits = options.StopBits,
                SlaveAddress = options.SlaveAddress,
            };

            transport = new SerialPortTransport(settings, _loggerFactory.CreateLogger<SerialPortTransport>());
            label = $"{settings.PortName} ({settings.BaudRate},{settings.DataBits},{settings.Parity},{settings.StopBits})";
        }

        var client = new RcbClient(transport, clientOptions, _loggerFactory.CreateLogger<RcbClient>());

        try
        {
            await client.OpenAsync(cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            await client.DisposeAsync().ConfigureAwait(false);
            throw;
        }

        _logger.LogInformation("命令 {Command} 已连接 {Device}", options.Command, label);
        return new Session(client, label);
    }

    private void WriteSnapshotText(string label, CommandLineOptions options, RcbSnapshot snapshot)
    {
        _out.WriteLine(string.Create(CultureInfo.InvariantCulture, $"设备  {label}（从站 {options.SlaveAddress}）"));
        _out.WriteLine(string.Create(CultureInfo.InvariantCulture, $"电压  {snapshot.Voltage,6:F1} V"));
        _out.WriteLine(string.Create(CultureInfo.InvariantCulture, $"电流  {snapshot.Current,6:F1} A"));
        _out.WriteLine(snapshot.IsRunning ? "状态  运行" : "状态  停止");
    }

    private void WriteSampleLine(RcbSnapshot snapshot, bool rewrite)
    {
        var line = string.Create(
            CultureInfo.InvariantCulture,
            $"{DateTime.Now:HH:mm:ss}  {snapshot.Voltage,6:F1} V  {snapshot.Current,7:F1} A  {(snapshot.IsRunning ? "运行" : "停止")}");

        if (!rewrite)
        {
            _out.WriteLine(line);
            return;
        }

        // 原地刷新：回车回到行首，末尾多写空格盖掉上一次的残留字符
        _out.Write('\r');
        _out.Write(line);
        _out.Write("      ");
    }

    private void WriteJson<T>(T value, bool indented) =>
        _out.WriteLine(JsonSerializer.Serialize(value, indented ? IndentedJson : CompactJson));

    private static SnapshotPayload ToPayload(string label, CommandLineOptions options, RcbSnapshot snapshot) =>
        new(
            true,
            label,
            options.SlaveAddress,
            Math.Round(snapshot.Voltage, 2),
            Math.Round(snapshot.Current, 2),
            snapshot.IsRunning,
            snapshot.IsRunning ? "运行" : "停止",
            DateTimeOffset.Now.ToString("yyyy-MM-dd'T'HH:mm:ss.fffzzz", CultureInfo.InvariantCulture));

    private static string Describe(RcbSnapshot snapshot) => string.Create(
        CultureInfo.InvariantCulture,
        $"{(snapshot.IsRunning ? "运行" : "停止")} / {snapshot.Voltage:F1} V / {snapshot.Current:F1} A");

    private sealed record SnapshotPayload(
        bool Ok,
        string Device,
        int SlaveAddress,
        double Voltage,
        double Current,
        bool Running,
        string State,
        string Timestamp);

    private sealed record CheckPayload(string Name, bool Ok, string? Detail);

    private sealed class Session(RcbClient client, string label) : IAsyncDisposable
    {
        internal RcbClient Client { get; } = client;

        internal string Label { get; } = label;

        public async ValueTask DisposeAsync() => await Client.DisposeAsync().ConfigureAwait(false);
    }
}