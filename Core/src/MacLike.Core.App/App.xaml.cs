using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using MacLike.Core.App.ViewModels;
using MacLike.Core.Infrastructure.Composition;
using Drawing = System.Drawing;
using WinForms = System.Windows.Forms;

namespace MacLike.Core.App;

public partial class App : System.Windows.Application
{
    private const string MutexName = "MacLike.Core.SingleInstance";

    private Mutex? _mutex;
    private CoreContainer? _core;
    private MainWindow? _window;
    private WinForms.NotifyIcon? _tray;
    private bool _exiting;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        ShutdownMode = ShutdownMode.OnExplicitShutdown;

        var dataRoot = ReadDataRoot(e.Args);
        _mutex = new Mutex(true, BuildMutexName(dataRoot), out var createdNew);
        if (!createdNew)
        {
            System.Windows.MessageBox.Show("MacLike Core 已经在运行，请从托盘图标打开。", "MacLike Core",
                MessageBoxButton.OK, MessageBoxImage.Information);
            Shutdown();
            return;
        }

        try
        {
            _core = CoreContainer.CreateDefault(dataRoot: dataRoot);
        }
        catch (Exception ex)
        {
            System.Windows.MessageBox.Show("MacLike Core 启动失败：\n" + ex.Message, "MacLike Core",
                MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
            return;
        }

        DispatcherUnhandledException += (_, args) =>
        {
            _core?.Log.Error("界面线程异常", args.Exception);
            System.Windows.MessageBox.Show("发生了一个错误，已写入日志：\n" + args.Exception.Message,
                "MacLike Core", MessageBoxButton.OK, MessageBoxImage.Warning);
            args.Handled = true;
        };

        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
        {
            if (args.ExceptionObject is Exception ex)
            {
                _core?.Log.Error("未处理异常", ex);
            }
        };

        var settings = _core.SettingsStore.Load();
        if (!settings.FirstRunCompleted)
        {
            settings.FirstRunCompleted = true;
            _core.SettingsStore.Save(settings);
        }

        var viewModel = new MainViewModel(_core);
        _window = new MainWindow(viewModel);
        CreateTray(viewModel);
        _window.Show();
        _core.Log.Info("MacLike Core 已启动");
        // 后台向服务端登记/同步试用，不阻塞界面；离线时本地 7 天试用照常。
        _ = Task.Run(async () =>
        {
            try
            {
                await _core.License.EnsureTrialAsync().ConfigureAwait(false);
                Dispatcher.Invoke(() => viewModel.RefreshLicenseStatus());
            }
            catch (Exception ex)
            {
                _core.Log.Warn("试用同步失败（本地试用不受影响）", ex);
            }
        });
    }

    private static string? ReadDataRoot(string[] args)
    {
        for (var i = 0; i < args.Length; i++)
        {
            if (string.Equals(args[i], "--data-root", StringComparison.OrdinalIgnoreCase))
            {
                return i + 1 < args.Length ? args[i + 1] : null;
            }

            if (args[i].StartsWith("--data-root=", StringComparison.OrdinalIgnoreCase))
            {
                return args[i]["--data-root=".Length..];
            }
        }

        return null;
    }

    private static string BuildMutexName(string? dataRoot)
    {
        if (string.IsNullOrWhiteSpace(dataRoot))
        {
            return MutexName;
        }

        try
        {
            var normalized = Path.GetFullPath(
                Environment.ExpandEnvironmentVariables(dataRoot.Trim())).ToLowerInvariant();
            var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(normalized)))[..16];
            return MutexName + "." + hash;
        }
        catch
        {
            return MutexName;
        }
    }

    private void CreateTray(MainViewModel viewModel)
    {
        _tray = new WinForms.NotifyIcon
        {
            Text = "MacLike Core",
            Visible = true,
        };

        try
        {
            var exe = Environment.ProcessPath;
            _tray.Icon = exe is null ? Drawing.SystemIcons.Application : Drawing.Icon.ExtractAssociatedIcon(exe) ?? Drawing.SystemIcons.Application;
        }
        catch
        {
            _tray.Icon = Drawing.SystemIcons.Application;
        }

        var menu = new WinForms.ContextMenuStrip();
        menu.Items.Add("打开主界面", null, (_, _) => ShowWindow());
        menu.Items.Add("立即体检", null, (_, _) =>
        {
            viewModel.RefreshAll("已重新扫描。");
            viewModel.Navigate("health");
            ShowWindow();
        });
        menu.Items.Add("应用主题", null, (_, _) =>
        {
            ShowWindow();
            viewModel.ApplyTheme();
        });
        menu.Items.Add(new WinForms.ToolStripSeparator());
        menu.Items.Add("退出", null, (_, _) => ExitApp());

        _tray.ContextMenuStrip = menu;
        _tray.DoubleClick += (_, _) => ShowWindow();
    }

    private void ShowWindow()
    {
        if (_window is null)
        {
            return;
        }

        _window.ShowAndActivate();
    }

    private void ExitApp()
    {
        if (_exiting)
        {
            return;
        }

        _exiting = true;
        try
        {
            if (_tray is not null)
            {
                _tray.Visible = false;
                _tray.Dispose();
            }
        }
        catch
        {
            // 退出路径不抛。
        }

        _core?.Log.Info("MacLike Core 退出");
        _window?.CloseForExit();
        Shutdown();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        try
        {
            _tray?.Dispose();
        }
        catch
        {
            // ignore
        }

        _mutex?.Dispose();
        base.OnExit(e);
    }
}


