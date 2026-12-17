using System;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows.Input;
using MacLike.Core.App.Mvvm;
using MacLike.Core.Domain.Components;

namespace MacLike.Core.App.ViewModels;

public sealed class ComponentRowViewModel : ObservableObject
{
    private readonly MainViewModel _main;
    private ComponentState _state;

    public ComponentRowViewModel(MainViewModel main, ComponentState state)
    {
        _main = main;
        _state = state;
        InstallCommand = new RelayCommand(Install, () => Descriptor.InstallAction.Length > 0);
        StartCommand = new RelayCommand(Start, () => _state.Installed);
        StopCommand = new RelayCommand(Stop, () => _state.Running);
        ToggleStartupCommand = new RelayCommand(ToggleStartup, () => _state.Installed);
        OpenRepoCommand = new RelayCommand(OpenRepo, () => Descriptor.Repo.Length > 0);
    }

    public ComponentDescriptor Descriptor => _state.Descriptor;

    public ComponentState State => _state;

    public string Name => Descriptor.Name;

    public string Id => Descriptor.Id;

    public string GroupText => Descriptor.Group switch
    {
        ComponentGroup.Core => "核心",
        ComponentGroup.Dock => "Dock",
        ComponentGroup.Tool => "工具",
        ComponentGroup.Search => "搜索",
        ComponentGroup.Share => "分享",
        _ => "其它",
    };

    public string SizeText => Descriptor.SizeMb <= 0 ? "—" : $"{Descriptor.SizeMb:0.0} MB";

    public string License => Descriptor.License;

    public string Description => Descriptor.Description;

    public string Repo => Descriptor.Repo;

    public string StatusText
    {
        get
        {
            var parts = new System.Collections.Generic.List<string>();
            parts.Add(_state.Installed ? "已安装" : "未安装");
            if (_state.Running)
            {
                parts.Add("运行中");
            }

            if (_state.StartupEnabled)
            {
                parts.Add("开机自启");
            }

            return string.Join(" · ", parts);
        }
    }

    public string PathText => string.IsNullOrWhiteSpace(_state.ResolvedPath) ? "路径未知" : _state.ResolvedPath;

    public string InstallAction => Descriptor.InstallAction;

    public string InstallButtonText => _state.Installed ? "重装" : "安装";

    public string StartupButtonText => _state.StartupEnabled ? "取消自启" : "设为自启";

    public ICommand InstallCommand { get; }

    public ICommand StartCommand { get; }

    public ICommand StopCommand { get; }

    public ICommand ToggleStartupCommand { get; }

    public ICommand OpenRepoCommand { get; }

    public void Update(ComponentState state)
    {
        _state = state;
        OnPropertyChanged(string.Empty);
    }

    private void Install()
    {
        if (!_main.EnsureLicenseUsable("安装组件"))
        {
            return;
        }

        var launched = _main.Core.Installer.Launch(Descriptor.InstallAction);
        _main.SetStatus(launched
            ? $"已调起安装：{Name}。安装完成后回到这里点「刷新」。"
            : $"无法调起安装 {Name}：MacLike.ps1 不可用。");
        _main.Core.Log.Info($"UI 触发安装：{Descriptor.Id} -> {Descriptor.InstallAction}");
    }

    private void Start()
    {
        if (!_main.EnsureLicenseUsable("启动组件"))
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(_state.ResolvedPath) || !File.Exists(_state.ResolvedPath))
        {
            _main.SetStatus($"{Name} 的可执行文件不存在，先安装。");
            return;
        }

        var ok = _main.Core.Process.Start(_state.ResolvedPath, null, Path.GetDirectoryName(_state.ResolvedPath));
        _main.SetStatus(ok ? $"已启动 {Name}。" : $"启动 {Name} 失败。");
        _main.RefreshAll();
    }

    private void Stop()
    {
        var target = string.IsNullOrWhiteSpace(Descriptor.Proc)
            ? Path.GetFileNameWithoutExtension(_state.ResolvedPath)
            : Descriptor.Proc;
        var count = _main.Core.Process.Stop(target);
        _main.SetStatus(count > 0 ? $"已停止 {Name}（{count} 个进程）。" : $"{Name} 当前没有在运行。");
        _main.RefreshAll();
    }

    private void ToggleStartup()
    {
        if (!_main.EnsureLicenseUsable("修改开机自启"))
        {
            return;
        }

        var changed = _state.StartupEnabled
            ? _main.Core.Startup.Remove(Name)
            : _main.Core.Startup.Add(Name, _state.ResolvedPath, Path.GetDirectoryName(_state.ResolvedPath));

        _main.SetStatus(changed
            ? (_state.StartupEnabled ? $"已取消 {Name} 开机自启。" : $"已设置 {Name} 开机自启。")
            : $"未能修改 {Name} 的开机自启。");
        _main.RefreshAll();
    }

    private void OpenRepo()
    {
        try
        {
            Process.Start(new ProcessStartInfo(Descriptor.Repo) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            _main.Core.Log.Warn($"打开仓库失败：{Descriptor.Repo}", ex);
            _main.SetStatus("打开仓库失败：" + ex.Message);
        }
    }
}
