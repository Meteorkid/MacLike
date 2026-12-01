using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows.Input;
using MacLike.Core.App.Mvvm;
using MacLike.Core.Domain.Common;
using MacLike.Core.Domain.Health;

namespace MacLike.Core.App.ViewModels;

public sealed class DashboardViewModel : ObservableObject
{
    private readonly MainViewModel _main;

    public DashboardViewModel(MainViewModel main)
    {
        _main = main;
        RefreshCommand = new RelayCommand(() => _main.RefreshAll("已刷新状态。"));
        CheckCommand = new RelayCommand(() => _main.Navigate("health"));
        ApplyCommand = new RelayCommand(() => _main.ApplyTheme());
        FixCommand = new RelayCommand(() =>
        {
            var count = _main.AutoFixConflicts();
            if (count == 0)
            {
                _main.SetStatus("没有可自动修复的 Dock 冲突。");
            }
        });
        InstallCoreCommand = new RelayCommand(() => InstallCore());
        ThemeCommand = new RelayCommand(() => _main.Navigate("theme"));
        Refresh();
    }

    public ICommand RefreshCommand { get; }

    public ICommand CheckCommand { get; }

    public ICommand ApplyCommand { get; }

    public ICommand FixCommand { get; }

    public ICommand InstallCoreCommand { get; }

    public ICommand ThemeCommand { get; }

    public ObservableCollection<HealthIssue> TopIssues { get; } = new();

    public int Score => _main.Report.Score;

    public double ScorePercent => _main.Report.Score;

    public string Grade => _main.Report.Grade;

    public string Summary => _main.Report.Summary;

    public string SystemLine => _main.SystemLine;

    public string ComponentLine => _main.ComponentLine;

    public string ThemeLine => _main.ThemeLine;

    public string IssueCountText => _main.Report.Issues.Count == 0
        ? "没有发现问题"
        : $"{_main.Report.ErrorCount} 个错误 · {_main.Report.WarningCount} 个警告";

    public bool HasAutoFix => _main.HasAutoFixableConflicts;

    public void Refresh()
    {
        TopIssues.Clear();
        foreach (var issue in _main.Report.Issues.Take(3))
        {
            TopIssues.Add(issue);
        }

        OnPropertyChanged(nameof(Score), nameof(ScorePercent), nameof(Grade), nameof(Summary),
            nameof(SystemLine), nameof(ComponentLine), nameof(ThemeLine), nameof(IssueCountText), nameof(HasAutoFix));
    }

    private void InstallCore()
    {
        var launched = _main.Core.Installer.Launch("core");
        _main.SetStatus(launched ? "已调起核心组件安装（Windhawk + AltSnap）。" : "安装器不可用，请检查 MacLike.ps1。");
    }
}
