using System.Globalization;
using System.Text;
using Rcb.Cli;
using Serilog;
using Serilog.Events;

// 远控盒命令行入口。真正的逻辑都在 CliRunner 里，这里只负责日志、Ctrl+C 和退出码。

try
{
    Console.OutputEncoding = Encoding.UTF8;
}
catch (IOException)
{
    // 输出被重定向时没有控制台可设置编码，忽略即可
}

var verbose = Array.Exists(args, static arg => arg is "--verbose" or "-v");
var logDirectory = Path.Combine(
    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
    "Rcb",
    "logs");
Directory.CreateDirectory(logDirectory);

Log.Logger = new LoggerConfiguration()
    .MinimumLevel.Is(LogEventLevel.Information)
    .MinimumLevel.Override("Rcb", verbose ? LogEventLevel.Debug : LogEventLevel.Warning)
    .WriteTo.File(
        Path.Combine(logDirectory, "rcb-.log"),
        rollingInterval: RollingInterval.Day,
        retainedFileCountLimit: 14,
        formatProvider: CultureInfo.InvariantCulture,
        outputTemplate: "{Timestamp:yyyy-MM-dd HH:mm:ss.fff} [{Level:u3}] {SourceContext}: {Message:lj}{NewLine}{Exception}")
    .CreateLogger();

using var loggerFactory = new Serilog.Extensions.Logging.SerilogLoggerFactory(Log.Logger, dispose: false);
using var cancellation = new CancellationTokenSource();

Console.CancelKeyPress += (_, eventArgs) =>
{
    eventArgs.Cancel = true;
    cancellation.Cancel();
};

var runner = new CliRunner(Console.Out, Console.Error, loggerFactory: loggerFactory);
var exitCode = (int)ExitCode.Ok;

try
{
    exitCode = await runner.RunAsync(args, cancellation.Token).ConfigureAwait(false);
}
catch (OperationCanceledException)
{
    exitCode = (int)ExitCode.Canceled;
}
catch (Exception ex)
{
    Log.Fatal(ex, "命令执行中出现未处理的异常");
    Console.Error.WriteLine($"未预期的错误：{ex.Message}");
    Console.Error.WriteLine($"详细日志：{logDirectory}");
    exitCode = (int)ExitCode.Io;
}

Log.CloseAndFlush();
return exitCode;