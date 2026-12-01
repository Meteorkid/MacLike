using System;
using System.ComponentModel;
using System.Windows;
using MacLike.Core.App.ViewModels;

namespace MacLike.Core.App;

public partial class MainWindow : Window
{
    private readonly MainViewModel _viewModel;
    private bool _allowClose;

    public MainWindow(MainViewModel viewModel)
    {
        _viewModel = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
        InitializeComponent();
        DataContext = viewModel;
        Closing += OnClosing;
    }

    /// <summary>托盘菜单的"退出"走这里，绕过"关闭即隐藏"。</summary>
    public void CloseForExit()
    {
        _allowClose = true;
        Close();
    }

    public void ShowAndActivate()
    {
        Show();
        if (WindowState == WindowState.Minimized)
        {
            WindowState = WindowState.Normal;
        }

        Activate();
        Topmost = true;
        Topmost = false;
    }

    private void OnClosing(object? sender, CancelEventArgs e)
    {
        if (_allowClose)
        {
            return;
        }

        e.Cancel = true;
        Hide();
        _viewModel.SetStatus("已最小化到托盘，双击托盘图标可恢复。");
    }
}
