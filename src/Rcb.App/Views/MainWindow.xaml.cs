using System.Windows;
using Rcb.App.ViewModels;

namespace Rcb.App.Views;

/// <summary>主窗口。界面逻辑全部在 <c>MainViewModel</c>，这里只负责加载 XAML 并挂上 DataContext。</summary>
public partial class MainWindow : Window
{
    /// <summary>由依赖注入容器创建，同时注入 ViewModel 作为 DataContext。</summary>
    public MainWindow(MainViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
    }
}