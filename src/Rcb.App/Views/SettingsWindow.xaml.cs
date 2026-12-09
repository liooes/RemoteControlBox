using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Rcb.App.ViewModels;

namespace Rcb.App.Views;

/// <summary>设置窗口。DataContext 由 <see cref="Services.DialogService"/> 注入。</summary>
public partial class SettingsWindow : Window
{
    private SettingsViewModel? _viewModel;

    /// <summary>创建窗口并挂接 ViewModel 事件。</summary>
    public SettingsWindow()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
        Closed += OnClosed;
    }

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (_viewModel is not null)
        {
            _viewModel.RequestClose -= OnRequestClose;
        }

        _viewModel = e.NewValue as SettingsViewModel;

        if (_viewModel is not null)
        {
            _viewModel.RequestClose += OnRequestClose;
        }
    }

    private void OnClosed(object? sender, EventArgs e)
    {
        if (_viewModel is not null)
        {
            _viewModel.RequestClose -= OnRequestClose;
        }
    }

    private void OnRequestClose(object? sender, bool dialogResult) => DialogResult = dialogResult;

    private void OnCloseClick(object sender, RoutedEventArgs e) => DialogResult = false;

    // 无系统标题栏，自己实现拖动（仅左键按下时才拖，避免和内容区的点击冲突）
    private void OnTitleBarMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.Left)
        {
            DragMove();
        }
    }

    // PasswordBox 出于安全设计不支持双向绑定，这里显式把值转交给 ViewModel
    private void OnPasswordChanged(object sender, RoutedEventArgs e)
    {
        if (_viewModel is not null && sender is PasswordBox box)
        {
            _viewModel.PasswordInput = box.Password;
        }
    }
}