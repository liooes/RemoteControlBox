using System.Windows;
using Microsoft.Extensions.DependencyInjection;
using Rcb.App.ViewModels;
using Rcb.App.Views;

namespace Rcb.App.Services;

/// <summary>把"弹窗"从 ViewModel 中解耦，便于替换实现与测试。</summary>
public interface IDialogService
{
    /// <summary>提示错误。</summary>
    void ShowError(string message, string title = "错误");

    /// <summary>提示信息。</summary>
    void ShowInfo(string message, string title = "提示");

    /// <summary>打开设置窗口，返回是否保存了修改。</summary>
    bool ShowSettings();
}

/// <summary>基于 WPF MessageBox / Window 的实现。</summary>
public sealed class DialogService : IDialogService
{
    private readonly IServiceProvider _services;

    /// <summary>创建对话框服务。</summary>
    public DialogService(IServiceProvider services) => _services = services;

    /// <inheritdoc />
    public void ShowError(string message, string title = "错误") =>
        Show(message, title, MessageBoxImage.Error);

    /// <inheritdoc />
    public void ShowInfo(string message, string title = "提示") =>
        Show(message, title, MessageBoxImage.Information);

    /// <inheritdoc />
    public bool ShowSettings()
    {
        return Invoke(() =>
        {
            var window = new SettingsWindow
            {
                Owner = Application.Current?.MainWindow,
                DataContext = _services.GetRequiredService<SettingsViewModel>(),
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
            };

            return window.ShowDialog() == true;
        });
    }

    private static void Show(string message, string title, MessageBoxImage icon) =>
        Invoke(() =>
        {
            var owner = Application.Current?.MainWindow;
            if (owner is not null)
            {
                MessageBox.Show(owner, message, title, MessageBoxButton.OK, icon);
            }
            else
            {
                MessageBox.Show(message, title, MessageBoxButton.OK, icon);
            }

            return true;
        });

    private static T Invoke<T>(Func<T> action)
    {
        var dispatcher = Application.Current?.Dispatcher;
        return dispatcher is null || dispatcher.CheckAccess() ? action() : dispatcher.Invoke(action);
    }
}