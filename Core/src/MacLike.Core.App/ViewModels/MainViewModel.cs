using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows;
using MacLike.Core.App.Mvvm;
using MacLike.Core.Application.Licensing;
using MacLike.Core.Application.Services;
using MacLike.Core.Domain.Common;
using MacLike.Core.Domain.Components;
using MacLike.Core.Domain.Conflicts;
using MacLike.Core.Domain.Health;
using MacLike.Core.Domain.Host;
using MacLike.Core.Domain.Theme;
using MacLike.Core.Infrastructure.Composition;

namespace MacLike.Core.App.ViewModels;

public sealed class NavItem
{
    public NavItem(string key, string title, string glyph, object content)
    {
        Key = key;
        Title = title;
        Glyph = glyph;
        Content = content;
    }

    public string Key { get; }

    public string Title { get; }

    public string Glyph { get; }

    public object Content { get; }
}

/// <summary>
/// 一个共享的 UI 状态：所有页面围绕同一份主题 / 组件状态 / 体检报告，
/// 任何操作完成后统一刷新，不会出现"这页说装了、那页说没装"。
/// </summary>
public sealed class MainViewModel : ObservableObject
{
    private ThemeDocument _theme;
    private IReadOnlyList<ComponentState> _states;
    private HealthReport _report;
    private ResolvedTheme _resolved;
    private NavItem _selectedSection;
    private string _statusMessage = "就绪";
    private bool _hasAutoFixable;

    public MainViewModel(CoreContainer core)
    {
        Core = core ?? throw new ArgumentNullException(nameof(core));
        _theme = core.ThemeStore.Load();
        _states = core.Scanner.Scan();
        _resolved = ThemeResolver.Resolve(_theme);
        _report = core.Check(_theme, _states);
        _hasAutoFixable = ResolveHasAutoFixable();
        LicenseStatus = core.License.EnsureLocalTrial();

        Dashboard = new DashboardViewModel(this);
        ThemePage = new ThemeViewModel(this);
        Components = new ComponentsViewModel(this);
        Health = new HealthViewModel(this);
        Snapshots = new SnapshotsViewModel(this);
        Settings = new SettingsViewModel(this);

        Sections = new ObservableCollection<NavItem>
        {
            new("dashboard", "总览", "◎", Dashboard),
            new("theme", "主题", "◧", ThemePage),
            new("components", "组件", "▦", Components),
            new("health", "体检", "✚", Health),
            new("snapshots", "快照", "◷", Snapshots),
            new("settings", "设置", "⚙", Settings),
        };

        _selectedSection = Sections[0];
    }

    public CoreContainer Core { get; }

    public LicenseStatus LicenseStatus { get; private set; }

    public bool IsLicenseUsable => LicenseStatus.IsUsable;

    public void RefreshLicenseStatus()
    {
        LicenseStatus = Core.License.GetStatus();
        OnPropertyChanged(nameof(LicenseStatus), nameof(IsLicenseUsable));
        Settings.RefreshLicense();
    }

    /// <summary>到期锁定付费功能；返回 false 并引导到设置页激活（数据与激活入口保留）。</summary>
    public bool EnsureLicenseUsable(string actionZh)
    {
        RefreshLicenseStatus();
        if (LicenseStatus.IsUsable)
        {
            return true;
        }

        Navigate("settings");
        StatusMessage = $"{actionZh}已锁定：{LicenseStatus.MessageZh}";
        return false;
    }

    public ThemeDocument Theme => _theme;

    public IReadOnlyList<ComponentState> States => _states;

    public HealthReport Report => _report;

    public ResolvedTheme Resolved => _resolved;

    public ObservableCollection<NavItem> Sections { get; }

    public DashboardViewModel Dashboard { get; }

    public ThemeViewModel ThemePage { get; }

    public ComponentsViewModel Components { get; }

    public HealthViewModel Health { get; }

    public SnapshotsViewModel Snapshots { get; }

    public SettingsViewModel Settings { get; }

    public NavItem SelectedSection
    {
        get => _selectedSection;
        set
        {
            if (SetProperty(ref _selectedSection, value))
            {
                OnPropertyChanged(nameof(CurrentContent), nameof(CurrentSectionKey));
            }
        }
    }

    public object CurrentContent => _selectedSection.Content;

    public string CurrentSectionKey => _selectedSection.Key;

    public string StatusMessage
    {
        get => _statusMessage;
        private set => SetProperty(ref _statusMessage, value);
    }

    public string VersionText => $"{CoreInfo.Name} {CoreInfo.Version}";

    public string SystemLine => $"{_report.System.Caption} · build {_report.System.BuildNumber} · {(_report.System.IsAdmin ? "管理员" : "标准权限")}";

    public string ComponentLine => $"组件 {_report.InstalledCount}/{_report.ComponentCount} 已装 · {_report.RunningCount} 个在运行";

    public string ThemeLine => $"{Theme.Name} · Dock {Resolved.DockProviderName} · 图标 {Theme.Dock.IconSize}px";

    public void Navigate(string key)
    {
        var target = Sections.FirstOrDefault(s => s.Key == key);
        if (target is not null)
        {
            SelectedSection = target;
        }
    }

    public void SetStatus(string message)
    {
        StatusMessage = message;
    }

    /// <summary>扫描组件 + 重新体检 + 所有页面同步。</summary>
    public void RefreshAll(string? status = null)
    {
        try
        {
            _states = Core.Scanner.Scan();
            _resolved = ThemeResolver.Resolve(_theme);
            _report = Core.Check(_theme, _states);
            _hasAutoFixable = ResolveHasAutoFixable();
            OnPropertyChanged(nameof(Theme), nameof(States), nameof(Report), nameof(Resolved),
                nameof(SystemLine), nameof(ComponentLine), nameof(ThemeLine), nameof(HasAutoFixableConflicts));
            Dashboard.Refresh();
            ThemePage.RefreshSummary();
            ThemePage.RefreshConfigAdapterSummary();
            Components.Refresh();
            Health.Refresh();
            Snapshots.Refresh();
            Settings.Refresh();
            if (status is not null)
            {
                StatusMessage = status;
            }
        }
        catch (Exception ex)
        {
            Core.Log.Error("刷新失败", ex);
            StatusMessage = "刷新失败：" + ex.Message;
        }
    }

    /// <summary>只重算主题相关（编辑主题时不必重扫全部进程）。</summary>
    public void RefreshThemeState()
    {
        _resolved = ThemeResolver.Resolve(_theme);
        _report = Core.Check(_theme, _states);
        _hasAutoFixable = ResolveHasAutoFixable();
        OnPropertyChanged(nameof(Theme), nameof(Resolved), nameof(Report), nameof(ThemeLine), nameof(HasAutoFixableConflicts));
        Dashboard.Refresh();
        ThemePage.RefreshSummary();
        ThemePage.RefreshConfigAdapterSummary();
        Health.Refresh();
    }

    public void ReloadThemeFromDisk()
    {
        _theme = Core.ThemeStore.Load();
        _resolved = ThemeResolver.Resolve(_theme);
        _report = Core.Check(_theme, _states);
        _hasAutoFixable = ResolveHasAutoFixable();
        OnPropertyChanged(nameof(Theme), nameof(Resolved), nameof(Report), nameof(ThemeLine), nameof(HasAutoFixableConflicts));
        ThemePage.RefreshFromTheme();
        Dashboard.Refresh();
        Health.Refresh();
    }

    /// <summary>应用主题：先快照、再执行计划，失败也能回滚。</summary>
    public void ApplyTheme()
    {
        if (!EnsureLicenseUsable("应用主题"))
        {
            return;
        }

        var validation = ThemeValidator.Validate(_theme);
        if (!validation.IsValid)
        {
            Navigate("theme");
            StatusMessage = "主题校验未通过，先在「主题」页修正。";
            return;
        }

        var plan = Core.Apply.BuildPlan(Resolved, _states);
        if (plan.Actions.Count == 0)
        {
            StatusMessage = "没有需要执行的步骤，组件已经符合主题。";
            return;
        }

        var preview = string.Join("\n", plan.Actions.Select(a => "· " + a.Description));
        var answer = System.Windows.MessageBox.Show(
            "将执行以下步骤：\n\n" + preview + "\n\n执行前会自动创建快照，可随时回滚。",
            "应用主题",
            MessageBoxButton.OKCancel,
            MessageBoxImage.Question);
        if (answer != MessageBoxResult.OK)
        {
            StatusMessage = "已取消应用。";
            return;
        }

        var snapshot = Core.Snapshots.Capture("before-apply", _theme, _states);
        Core.Log.Info($"应用主题前快照：{snapshot.FileName}");
        var result = Core.Apply.Execute(plan, _states, dryRun: false);
        StatusMessage = result.Success
            ? $"已应用 · {result.Summary} · 快照 {snapshot.FileName}"
            : $"执行有 {result.FailedCount} 步失败，可在「快照」页回滚。";

        RefreshAll();
    }

    /// <summary>只修 Dock 类冲突：停掉多余的、关掉多余自启。返回处理条数。</summary>
    public int AutoFixConflicts()
    {
        if (!EnsureLicenseUsable("自动修复冲突"))
        {
            return 0;
        }

        var report = Core.Conflicts.Analyze(BuildContext());
        var handled = 0;

        foreach (var finding in report.Findings.Where(f => f.AutoFixable && f.PreferredComponentId.Length > 0))
        {
            foreach (var id in finding.Components.Where(id => !string.Equals(id, finding.PreferredComponentId, StringComparison.OrdinalIgnoreCase)))
            {
                var state = _states.FirstOrDefault(s => string.Equals(s.Id, id, StringComparison.OrdinalIgnoreCase));
                if (state is null)
                {
                    continue;
                }

                if (state.Running)
                {
                    Core.Process.Stop(state.Descriptor.Proc);
                    handled++;
                }

                if (state.StartupEnabled)
                {
                    Core.Startup.Remove(state.Name);
                    handled++;
                }
            }
        }

        if (handled > 0)
        {
            RefreshAll($"已修复 {handled} 处 Dock 冲突。");
        }

        return handled;
    }

    public ConflictContext BuildContext()
        => new()
        {
            Theme = _theme,
            Components = _states,
            System = Core.SystemInfo.GetProfile(),
            WindhawkMods = Core.Windhawk.GetMods(),
            StartupEntries = Core.Startup.List().Select(e => e.Label).ToList(),
        };

    public bool HasAutoFixableConflicts => _hasAutoFixable;

    private bool ResolveHasAutoFixable()
    {
        try
        {
            return Core.Conflicts.Analyze(BuildContext()).Findings.Any(f => f.AutoFixable);
        }
        catch (Exception ex)
        {
            Core.Log.Error("冲突分析失败", ex);
            return false;
        }
    }

    public string SeverityText(Severity severity) => severity switch
    {
        Severity.Error => "错误",
        Severity.Warning => "警告",
        _ => "提示",
    };
}

