using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Rcb.App.Security;
using Rcb.App.Services;
using Rcb.App.Settings;
using Rcb.App.ViewModels;
using Rcb.App.Views;
using Serilog;
using Serilog.Events;

namespace Rcb.App;

/// <summary>应用入口：装配依赖注入容器、日志与主窗口。</summary>
public partial class App : Application
{
    private IHost? _host;

    /// <inheritdoc />
    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += OnDomainUnhandledException;
        TaskScheduler.UnobservedTaskException += OnUnobservedTaskException;

        try
        {
            var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
            {
                ContentRootPath = AppContext.BaseDirectory,
                Args = e.Args,
            });

            ConfigureLogging(builder);
            ConfigureServices(builder, AppOptions.Parse(e.Args));

            _host = builder.Build();
            await _host.StartAsync().ConfigureAwait(true);

            var window = _host.Services.GetRequiredService<MainWindow>();
            MainWindow = window;
            window.Show();

            Log.Information("应用已启动，版本 {Version}", typeof(App).Assembly.GetName().Version);

            // 演示模式：自动连接内置模拟器，方便没有硬件时展示界面
            await _host.Services.GetRequiredService<MainViewModel>().StartDemoAsync().ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            Log.Fatal(ex, "应用启动失败");
            MessageBox.Show(
                $"应用启动失败：{ex.Message}\n\n详细信息见日志：{LogDirectory}",
                "远控盒调试工具",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            Shutdown(1);
        }
    }

    /// <inheritdoc />
    protected override async void OnExit(ExitEventArgs e)
    {
        if (_host is not null)
        {
            try
            {
                await _host.StopAsync(TimeSpan.FromSeconds(3)).ConfigureAwait(false);

                if (_host is IAsyncDisposable asyncDisposable)
                {
                    await asyncDisposable.DisposeAsync().ConfigureAwait(false);
                }
                else
                {
                    _host.Dispose();
                }
            }
            catch (Exception ex) when (ex is OperationCanceledException or ObjectDisposedException)
            {
                Log.Warning(ex, "关闭宿主时出现异常，已忽略。");
            }

            _host = null;
        }

        Log.Information("应用已退出");
        Log.CloseAndFlush();
        base.OnExit(e);
    }

    /// <summary>日志目录，界面上也会提示给现场人员。</summary>
    private static string LogDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Rcb", "logs");

    private static void ConfigureLogging(HostApplicationBuilder builder)
    {
        Directory.CreateDirectory(LogDirectory);

        Log.Logger = new LoggerConfiguration()
            .MinimumLevel.Information()
            .MinimumLevel.Override("Rcb", LogEventLevel.Debug)
            .Enrich.FromLogContext()
            .WriteTo.Console(formatProvider: CultureInfo.InvariantCulture)
            .WriteTo.File(
                Path.Combine(LogDirectory, "rcb-.log"),
                rollingInterval: RollingInterval.Day,
                retainedFileCountLimit: 14,
                formatProvider: CultureInfo.InvariantCulture,
                outputTemplate: "{Timestamp:yyyy-MM-dd HH:mm:ss.fff} [{Level:u3}] {SourceContext}: {Message:lj}{NewLine}{Exception}")
            .CreateLogger();

        // 统一走 Serilog，去掉默认的控制台/Debug 提供器
        builder.Logging.ClearProviders();
        builder.Services.AddSerilog(Log.Logger, dispose: false);
    }

    private static void ConfigureServices(HostApplicationBuilder builder, AppOptions options)
    {
        // appsettings.json 只提供出厂默认值，用户改动落在 %APPDATA%\Rcb\settings.json
        var defaults = builder.Configuration.GetSection("Rcb").Get<AppSettings>() ?? new AppSettings();

        builder.Services.AddSingleton(options);
        builder.Services.AddSingleton(defaults);
        builder.Services.AddSingleton<IUserSettingsStore, UserSettingsStore>();
        builder.Services.AddSingleton<ICredentialService, Pbkdf2CredentialService>();
        builder.Services.AddSingleton<DeviceSession>();
        builder.Services.AddSingleton<IDialogService, DialogService>();
        builder.Services.AddSingleton<MainViewModel>();
        builder.Services.AddSingleton<MainWindow>();
        builder.Services.AddTransient<SettingsViewModel>();
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        Log.Error(e.Exception, "未处理的界面线程异常");

        MessageBox.Show(
            $"发生未处理的错误：{e.Exception.Message}\n\n程序将尝试继续运行，详细信息见日志。",
            "远控盒调试工具",
            MessageBoxButton.OK,
            MessageBoxImage.Error);

        // 已记录并提示，避免一次偶发异常就整个进程退出
        e.Handled = true;
    }

    private static void OnDomainUnhandledException(object sender, UnhandledExceptionEventArgs e) =>
        Log.Fatal(e.ExceptionObject as Exception, "未处理的非界面线程异常，进程即将退出");

    private static void OnUnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs e)
    {
        Log.Error(e.Exception, "未观察到的任务异常");
        e.SetObserved();
    }
}