using System.Windows;
using System.Windows.Media.Animation;
using Rcb.App.ViewModels;

namespace Rcb.App.Views;

/// <summary>主窗口。界面逻辑全部在 <c>MainViewModel</c>，这里只负责窗口外壳与首帧动效。</summary>
public partial class MainWindow : Window
{
    /// <summary>由依赖注入容器创建，同时注入 ViewModel 作为 DataContext。</summary>
    public MainWindow(MainViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;

        Loaded += OnLoaded;
        StateChanged += OnStateChanged;

        // 无边框窗口最大化时会盖住任务栏，交给这个钩子把尺寸压回显示器工作区
        BorderlessWindowSizer.Attach(this);
    }

    /// <summary>
    /// 首帧入场动画：卡片依次淡入上浮。系统关闭了"在 Windows 中播放动画"时直接跳过，
    /// 尊重用户的辅助功能设置。
    /// </summary>
    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (!SystemParameters.ClientAreaAnimation)
        {
            return;
        }

        if (Resources["EntranceStoryboard"] is Storyboard storyboard)
        {
            storyboard.Begin(this, true);
        }
    }

    /// <summary>最大化 / 还原时同步标题栏按钮图标。</summary>
    private void OnStateChanged(object? sender, EventArgs e)
    {
        if (MaximizeGlyph is not null)
        {
            MaximizeGlyph.Text = WindowState == WindowState.Maximized ? "\uE923" : "\uE922";
        }
    }

    private void OnMinimizeClick(object sender, RoutedEventArgs e) => SystemCommands.MinimizeWindow(this);

    private void OnMaximizeRestoreClick(object sender, RoutedEventArgs e)
    {
        if (WindowState == WindowState.Maximized)
        {
            SystemCommands.RestoreWindow(this);
        }
        else
        {
            SystemCommands.MaximizeWindow(this);
        }
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => SystemCommands.CloseWindow(this);
}