using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using MacLike.Core.App.Mvvm;
using MacLike.Core.Application.Adapters;
using MacLike.Core.Application.Icons;
using MacLike.Core.Application.Services;
using MacLike.Core.Domain.Theme;
using MacLike.Core.Infrastructure.Icons;

namespace MacLike.Core.App.ViewModels;

public sealed class ThemeViewModel : ObservableObject
{
    private readonly MainViewModel _main;
    private string _validationSummary = "尚未校验";
    private string _adapterSummary = "正在检测组件配置…";
    private string _adapterDetail = string.Empty;
    private string _profileSummary = "正在读取主题档案…";
    private string _profileName;
    private string _iconSummary = "从 .icns / PNG 生成 16–1024 px PNG 和 icon.ico；只生成资源，不改系统图标；可随主题包携带，也可按公开契约接入 LiquiDock。";
    private ThemeProfileInfo? _selectedProfile;
    private IconPackInfo? _selectedIconPack;
    private bool _dirty;

    public ThemeViewModel(MainViewModel main)
    {
        _main = main;
        _profileName = Theme.Name;
        SaveCommand = new RelayCommand(Save);
        ResetCommand = new RelayCommand(Reset);
        ApplyCommand = new RelayCommand(() => _main.ApplyTheme());
        ImportCommand = new RelayCommand(Import);
        ImportPackCommand = new RelayCommand(ImportPack);
        ImportPackArchiveCommand = new RelayCommand(ImportPackArchive);
        ExportCommand = new RelayCommand(ExportTheme);
        ExportZipCommand = new RelayCommand(ExportThemeZip);
        SyncConfigsCommand = new RelayCommand(SyncConfigs);
        RestoreConfigsCommand = new RelayCommand(RestoreConfigs);
        SaveProfileCommand = new RelayCommand(SaveProfile);
        UseProfileCommand = new RelayCommand(UseProfile);
        DeleteProfileCommand = new RelayCommand(DeleteProfile);
        BuildIconPackCommand = new RelayCommand(BuildIconPack);
        ApplyDockIconsCommand = new RelayCommand(ApplyDockIcons);
        OpenIconsCommand = new RelayCommand(OpenIcons);
        ReloadCommand = new RelayCommand(() =>
        {
            _main.ReloadThemeFromDisk();
            _main.SetStatus("已从磁盘重新载入主题。");
        });
        RefreshConfigAdapterSummary();
        RefreshProfiles();
        RefreshIconPacks();
    }

    public ICommand SaveCommand { get; }

    public ICommand ResetCommand { get; }

    public ICommand ApplyCommand { get; }

    public ICommand ImportCommand { get; }

    public ICommand ImportPackCommand { get; }

    public ICommand ImportPackArchiveCommand { get; }

    public ICommand ExportCommand { get; }

    public ICommand ExportZipCommand { get; }

    public ICommand SyncConfigsCommand { get; }

    public ICommand RestoreConfigsCommand { get; }

    public ICommand SaveProfileCommand { get; }

    public ICommand UseProfileCommand { get; }

    public ICommand DeleteProfileCommand { get; }

    public ICommand BuildIconPackCommand { get; }

    public ICommand ApplyDockIconsCommand { get; }

    public ICommand OpenIconsCommand { get; }

    public ICommand ReloadCommand { get; }

    public ObservableCollection<ValidationIssue> Issues { get; } = new();

    public IReadOnlyList<string> DockProviders => ThemeDefaults.DockProviders;

    public IReadOnlyList<string> Positions => ThemeDefaults.DockPositions;

    public IReadOnlyList<string> BlurModes => ThemeDefaults.BlurModes;

    public IReadOnlyList<string> MinimizeModes => ThemeDefaults.MinimizeModes;

    public IReadOnlyList<string> Easings => ThemeDefaults.Easings;

    public string ValidationSummary
    {
        get => _validationSummary;
        private set => SetProperty(ref _validationSummary, value);
    }

    public bool IsDirty
    {
        get => _dirty;
        private set => SetProperty(ref _dirty, value);
    }

    public ObservableCollection<IconPackInfo> IconPacks { get; } = new();

    public IconPackInfo? SelectedIconPack
    {
        get => _selectedIconPack;
        set => SetProperty(ref _selectedIconPack, value);
    }

    public string AdapterSummary
    {
        get => _adapterSummary;
        private set => SetProperty(ref _adapterSummary, value);
    }

    public string AdapterDetail
    {
        get => _adapterDetail;
        private set => SetProperty(ref _adapterDetail, value);
    }

    public ObservableCollection<ThemeProfileInfo> Profiles { get; } = new();

    public ThemeProfileInfo? SelectedProfile
    {
        get => _selectedProfile;
        set
        {
            if (!SetProperty(ref _selectedProfile, value))
            {
                return;
            }

            if (value is not null)
            {
                ProfileName = value.Name;
            }
        }
    }

    public string ProfileName
    {
        get => _profileName;
        set => SetProperty(ref _profileName, value ?? string.Empty);
    }

    public string ProfileSummary
    {
        get => _profileSummary;
        private set => SetProperty(ref _profileSummary, value);
    }

    public string IconSummary
    {
        get => _iconSummary;
        private set => SetProperty(ref _iconSummary, value);
    }

    public string IconsPath => "图标目录：" + _main.Core.Paths.IconsDirectory;

    public string Name
    {
        get => Theme.Name;
        set => SetTheme(t => t.Name = value);
    }

    public string Accent
    {
        get => Theme.Appearance.Accent;
        set => SetTheme(t => t.Appearance.Accent = value.Trim());
    }

    public int CornerRadius
    {
        get => Theme.Appearance.CornerRadius;
        set => SetTheme(t => t.Appearance.CornerRadius = value);
    }

    public string Font
    {
        get => Theme.Appearance.Font;
        set => SetTheme(t => t.Appearance.Font = value);
    }

    public string Blur
    {
        get => Theme.Appearance.Blur;
        set => SetTheme(t => t.Appearance.Blur = value);
    }

    public string DockProvider
    {
        get => Theme.Targets.DockProvider;
        set => SetTheme(t => t.Targets.DockProvider = value);
    }

    public string DockPosition
    {
        get => Theme.Dock.Position;
        set => SetTheme(t => t.Dock.Position = value);
    }

    public int DockHeight
    {
        get => Theme.Dock.Height;
        set => SetTheme(t => t.Dock.Height = value);
    }

    public int IconSize
    {
        get => Theme.Dock.IconSize;
        set => SetTheme(t => t.Dock.IconSize = value);
    }

    public double Magnify
    {
        get => Theme.Dock.Magnify;
        set => SetTheme(t => t.Dock.Magnify = value);
    }

    public bool AutoHide
    {
        get => Theme.Dock.AutoHide;
        set => SetTheme(t => t.Dock.AutoHide = value);
    }

    public bool MenuBarEnabled
    {
        get => Theme.MenuBar.Enabled;
        set => SetTheme(t => t.MenuBar.Enabled = value);
    }

    public int MenuBarHeight
    {
        get => Theme.MenuBar.Height;
        set => SetTheme(t => t.MenuBar.Height = value);
    }

    public bool ShowClock
    {
        get => Theme.MenuBar.ShowClock;
        set => SetTheme(t => t.MenuBar.ShowClock = value);
    }

    public bool ShowBattery
    {
        get => Theme.MenuBar.ShowBattery;
        set => SetTheme(t => t.MenuBar.ShowBattery = value);
    }

    public string Minimize
    {
        get => Theme.Motion.Minimize;
        set => SetTheme(t => t.Motion.Minimize = value);
    }

    public int DurationMs
    {
        get => Theme.Motion.DurationMs;
        set => SetTheme(t => t.Motion.DurationMs = value);
    }

    public string Easing
    {
        get => Theme.Motion.Easing;
        set => SetTheme(t => t.Motion.Easing = value);
    }

    public bool UseAltSnap
    {
        get => Theme.Targets.UseAltSnap;
        set => SetTheme(t => t.Targets.UseAltSnap = value);
    }

    public bool UseQuickLook
    {
        get => Theme.Targets.UseQuickLook;
        set => SetTheme(t => t.Targets.UseQuickLook = value);
    }

    public bool UseWindhawkMenuBar
    {
        get => Theme.Targets.UseWindhawkMenuBar;
        set => SetTheme(t => t.Targets.UseWindhawkMenuBar = value);
    }

    public string DockSummary => $"{Theme.Targets.DockProvider} · {Theme.Dock.Position} · {Theme.Dock.Height}px";

    public string HintSummary => string.Join("\n", _main.Resolved.ComponentHints
        .Select(p => $"{p.Key}：{p.Value}"));

    public string ThemePath => _main.Core.Paths.ThemeFilePath;

    public string ProfilesPath => "档案目录：" + _main.Core.Paths.ProfilesDirectory;

    public void RefreshFromTheme()
    {
        IsDirty = false;
        OnPropertyChanged(string.Empty);
        RefreshSummary();
        RefreshConfigAdapterSummary();
        ProfileName = Theme.Name;
        RefreshProfiles();
    }

    public void RefreshSummary()
    {
        OnPropertyChanged(nameof(DockSummary), nameof(HintSummary), nameof(ThemePath));
    }

    public void RefreshConfigAdapterSummary()
    {
        try
        {
            var previews = _main.Core.ConfigAdapters.PreviewAll(_main.Theme, _main.States);
            if (previews.Count == 0)
            {
                AdapterSummary = "没有可用的组件配置适配器。";
                AdapterDetail = string.Empty;
                return;
            }

            AdapterSummary = string.Join(" · ", previews.Select(p =>
                $"{p.ComponentName}：{AdapterStateText(p)}"));
            AdapterDetail = string.Join("\n", previews.Select(p =>
                $"{p.FilePath}\n  {p.StatusText}" +
                (p.Changes.Any(c => c.Changed)
                    ? "\n  待同步：" + string.Join("、", p.Changes.Where(c => c.Changed).Select(c => c.Label))
                    : string.Empty)));
        }
        catch (Exception ex)
        {
            _main.Core.Log.Error("检测组件配置适配器失败", ex);
            AdapterSummary = "检测组件配置失败：" + ex.Message;
            AdapterDetail = string.Empty;
        }
    }

    public void SyncConfigs()
    {
        if (IsDirty)
        {
            _main.SetStatus("主题有未保存修改，先点「保存并校验」再同步组件配置。");
            return;
        }

        var validation = ThemeValidator.Validate(_main.Theme);
        if (!validation.IsValid)
        {
            _main.SetStatus("主题校验未通过，先修正再同步组件配置。");
            return;
        }

        var previews = _main.Core.ConfigAdapters.PreviewAll(_main.Theme, _main.States);
        var ready = previews.Where(p => p.CanApply).ToList();
        var blocked = previews.Where(p => p.Installed && p.State != ComponentConfigState.Ready).ToList();

        if (ready.Count == 0)
        {
            var reason = blocked.Count > 0
                ? "先处理：" + string.Join("、", blocked.Select(p => $"{p.ComponentName}（{p.StatusText}）"))
                : "没有可同步的组件配置；先安装并启动 Muelle / Flow，让它们生成配置文件。";
            _main.SetStatus(reason);
            RefreshConfigAdapterSummary();
            return;
        }

        var body = string.Join("\n\n", ready.Select(p =>
            $"{p.ComponentName}\n" +
            string.Join("\n", p.Changes.Where(c => c.Changed).Select(c =>
                $"  · {c.Label}：{c.CurrentValue} → {c.ProposedValue}"))));
        var blockedText = blocked.Count == 0
            ? string.Empty
            : "\n\n以下组件暂不处理：\n" + string.Join("\n", blocked.Select(p => $"· {p.ComponentName}：{p.StatusText}"));
        var answer = System.Windows.MessageBox.Show(
            "将写入以下组件配置：\n\n" + body + blockedText +
            "\n\n每个文件都会先备份到 MacLike\\backups\\components，写入后回读校验。继续？",
            "同步组件配置",
            MessageBoxButton.OKCancel,
            MessageBoxImage.Question);
        if (answer != MessageBoxResult.OK)
        {
            _main.SetStatus("已取消同步组件配置。");
            return;
        }

        var results = ready.Select(p => _main.Core.ConfigAdapters.Apply(p.ComponentId, _main.Theme, _main.States)).ToList();
        var ok = results.Count(r => r.Applied);
        var failed = results.Where(r => r.Failed).ToList();
        var message = failed.Count == 0
            ? $"已同步 {ok} 个组件配置。"
            : $"已同步 {ok} 个；失败 {failed.Count} 个：" + string.Join("；", failed.Select(r => r.Message));
        _main.SetStatus(message);
        RefreshConfigAdapterSummary();
    }

    public void RestoreConfigs()
    {
        var previews = _main.Core.ConfigAdapters.PreviewAll(_main.Theme, _main.States);
        var targets = new List<(string Id, string Name, string Backup)>();
        foreach (var preview in previews.Where(p => p.Installed && !p.ComponentRunning))
        {
            var latest = _main.Core.ConfigAdapters.Backups(preview.ComponentId).FirstOrDefault();
            if (latest is not null)
            {
                targets.Add((preview.ComponentId, preview.ComponentName, latest));
            }
        }

        if (targets.Count == 0)
        {
            _main.SetStatus("没有可恢复的组件配置备份；先同步一次配置生成 .bak 备份。");
            return;
        }

        var body = string.Join("\n", targets.Select(t => $"· {t.Name}：{Path.GetFileName(t.Backup)}"));
        var answer = System.Windows.MessageBox.Show(
            "将恢复以下组件最近一份配置备份：\n\n" + body +
            "\n\n恢复前会把当前文件另存为 .before-restore-时间戳。继续？",
            "恢复组件配置",
            MessageBoxButton.OKCancel,
            MessageBoxImage.Question);
        if (answer != MessageBoxResult.OK)
        {
            _main.SetStatus("已取消恢复组件配置。");
            return;
        }

        var results = targets.Select(t => _main.Core.ConfigAdapters.Restore(t.Id, t.Backup, _main.States)).ToList();
        var ok = results.Count(r => r.Applied);
        var failed = results.Where(r => r.Failed).ToList();
        _main.SetStatus(failed.Count == 0
            ? $"已恢复 {ok} 个组件配置备份。"
            : $"已恢复 {ok} 个；失败 {failed.Count} 个：" + string.Join("；", failed.Select(r => r.Message)));
        RefreshConfigAdapterSummary();
    }

    public void RefreshProfiles()
    {
        try
        {
            var selectedId = SelectedProfile?.Id;
            var profiles = _main.Core.ThemeProfiles.List();
            Profiles.Clear();
            foreach (var profile in profiles)
            {
                Profiles.Add(profile);
            }

            SelectedProfile = Profiles.FirstOrDefault(p => p.Id == selectedId)
                ?? Profiles.FirstOrDefault(p => string.Equals(p.Name, Theme.Name, StringComparison.OrdinalIgnoreCase))
                ?? Profiles.FirstOrDefault();

            ProfileSummary = Profiles.Count == 0
                ? "还没有主题档案。把当前主题保存为「工作」「娱乐」等档案，之后可一键切换。"
                : $"{Profiles.Count} 个档案；应用档案前会自动备份当前 theme.json。";
        }
        catch (Exception ex)
        {
            _main.Core.Log.Error("读取主题档案失败", ex);
            ProfileSummary = "读取主题档案失败：" + ex.Message;
        }
    }

    public void RefreshIconPacks()
    {
        try
        {
            var selectedId = SelectedIconPack?.Id;
            var packs = _main.Core.Icons.List();
            IconPacks.Clear();
            foreach (var pack in packs)
            {
                IconPacks.Add(pack);
            }

            SelectedIconPack = IconPacks.FirstOrDefault(p => p.Id == selectedId)
                ?? IconPacks.FirstOrDefault();
        }
        catch (Exception ex)
        {
            _main.Core.Log.Error("读取图标包失败", ex);
            IconSummary = "读取图标包失败：" + ex.Message;
        }
    }

    private void SaveProfile()
    {
        var name = string.IsNullOrWhiteSpace(ProfileName) ? Theme.Name : ProfileName.Trim();
        var candidate = Theme.Clone();
        candidate.Name = name;
        var validation = ThemeValidator.Validate(candidate);
        ShowIssues(validation);
        if (!validation.IsValid)
        {
            ValidationSummary = $"档案校验未通过：{validation.ErrorCount} 个错误、{validation.WarningCount} 个警告";
            _main.SetStatus("主题有错误，未保存档案。");
            return;
        }

        var existing = Profiles.FirstOrDefault(p =>
            string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));
        if (existing is not null)
        {
            var overwrite = System.Windows.MessageBox.Show(
                $"同名档案「{existing.Name}」已存在，是否覆盖？\n\n当前 theme.json 不会被修改。",
                "覆盖主题档案",
                MessageBoxButton.OKCancel,
                MessageBoxImage.Question);
            if (overwrite != MessageBoxResult.OK)
            {
                _main.SetStatus("已取消保存档案。");
                return;
            }
        }

        var result = _main.Core.ThemeProfiles.Save(name, Theme, overwrite: true);
        ValidationSummary = result.Message;
        _main.SetStatus(result.Saved
            ? $"档案已保存：{result.Name}"
            : "保存档案失败：" + result.Message);
        if (!result.Saved)
        {
            return;
        }

        RefreshProfiles();
        SelectedProfile = Profiles.FirstOrDefault(p => p.Id == result.Profile?.Id);
        ProfileName = result.Name;
    }

    private void UseProfile()
    {
        if (SelectedProfile is null)
        {
            _main.SetStatus("先选择一个主题档案。");
            return;
        }

        if (IsDirty)
        {
            var discard = System.Windows.MessageBox.Show(
                "当前主题有未保存修改。应用档案会丢弃这些修改，是否继续？",
                "应用主题档案",
                MessageBoxButton.OKCancel,
                MessageBoxImage.Warning);
            if (discard != MessageBoxResult.OK)
            {
                _main.SetStatus("已取消应用档案。");
                return;
            }
        }

        var inspected = _main.Core.ThemeProfiles.Inspect(SelectedProfile.Id);
        ShowIssues(inspected.Validation);
        if (!inspected.Validation.IsValid || inspected.Theme is null)
        {
            ValidationSummary = "档案校验未通过，未应用。";
            _main.SetStatus("档案校验未通过：" + inspected.Message);
            return;
        }

        var theme = inspected.Theme;
        var answer = System.Windows.MessageBox.Show(
            $"将应用档案「{inspected.Profile?.Name ?? theme.Name}」。\n\n" +
            $"Dock：{theme.Targets.DockProvider} · {theme.Dock.Height}px · 图标 {theme.Dock.IconSize}px\n" +
            "当前 theme.json 会先备份成 .bak-时间戳。确定继续？",
            "应用主题档案",
            MessageBoxButton.OKCancel,
            MessageBoxImage.Question);
        if (answer != MessageBoxResult.OK)
        {
            _main.SetStatus("已取消应用档案。");
            return;
        }

        var applied = _main.Core.ThemeProfiles.Apply(inspected);
        if (!applied.Applied)
        {
            ValidationSummary = applied.Message;
            _main.SetStatus("应用档案失败：" + applied.Message);
            return;
        }

        _main.ReloadThemeFromDisk();
        IsDirty = false;
        ProfileName = Theme.Name;
        ValidationSummary = applied.Message;
        _main.SetStatus($"已应用档案：{applied.Name}");
        RefreshProfiles();
    }

    private void DeleteProfile()
    {
        if (SelectedProfile is null)
        {
            _main.SetStatus("先选择一个主题档案。");
            return;
        }

        var answer = System.Windows.MessageBox.Show(
            $"删除档案「{SelectedProfile.Name}」？\n\n只删除 profiles 目录里的这一份，当前 theme.json 不受影响。",
            "删除主题档案",
            MessageBoxButton.OKCancel,
            MessageBoxImage.Warning);
        if (answer != MessageBoxResult.OK)
        {
            _main.SetStatus("已取消删除档案。");
            return;
        }

        var ok = _main.Core.ThemeProfiles.Delete(SelectedProfile.Id);
        _main.SetStatus(ok ? "主题档案已删除。" : "删除主题档案失败，请查看日志。");
        RefreshProfiles();
    }

    private void BuildIconPack()
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = "选择 macOS 图标",
            Filter = "图标文件 (*.icns;*.png)|*.icns;*.png|ICNS (*.icns)|*.icns|PNG (*.png)|*.png",
            CheckFileExists = true,
        };
        if (dialog.ShowDialog() != true)
        {
            return;
        }

        var result = _main.Core.Icons.Build(dialog.FileName);
        if (!result.Built || result.Pack is null)
        {
            IconSummary = "生成失败：" + result.Message;
            _main.SetStatus("图标包生成失败，详见日志。");
            return;
        }

        IconSummary = $"{result.Message} 目录：{result.Pack.Directory}";
        _main.SetStatus($"图标包已生成：{result.Pack.Name}");
        RefreshIconPacks();
        SelectedIconPack = IconPacks.FirstOrDefault(p => p.Id == result.Pack.Id);
        Open(result.Pack.Directory);
    }

    private void ApplyDockIcons()
    {
        if (SelectedIconPack is null)
        {
            _main.SetStatus("先在「图标包」里选择一个要接入 Dock 的图标包。");
            return;
        }

        var pack = new DockIconPack(
            SelectedIconPack.Id,
            SelectedIconPack.Name,
            SelectedIconPack.PrimaryPngPath);
        var preview = _main.Core.DockIcons.Preview(pack);
        if (!preview.CanApply)
        {
            IconSummary = preview.StatusText;
            _main.SetStatus("未写入 Dock 图标：" + preview.StatusText);
            return;
        }

        var lines = preview.Matches.Take(12)
            .Select(m => $"· {m.Label}（{m.MatchReason}）")
            .ToList();
        if (preview.Matches.Count > lines.Count)
        {
            lines.Add($"… 另 {preview.Matches.Count - lines.Count} 项");
        }

        var running = _main.States.Any(s =>
            string.Equals(s.Id, "liquidock", StringComparison.OrdinalIgnoreCase) && s.Running);
        var applyNote = running
            ? "\n\nLiquiDock 正在运行；写入后需要重启 LiquiDock 才会在 Dock 上看到新图标。"
            : string.Empty;
        var answer = System.Windows.MessageBox.Show(
            $"将把图标包「{SelectedIconPack.Id}」写入 LiquiDock 的公开 items.txt：\n\n" +
            string.Join("\n", lines) +
            $"\n\n文件：{preview.ItemsPath}\n" +
            "只改普通 [item] 的 icon 字段；注释、未知键、system/分隔条/插件项、带 icon-credit 的第三方项不动。写前备份当前文件。" +
            applyNote + "\n\n继续？",
            "接入 LiquiDock 图标",
            MessageBoxButton.OKCancel,
            MessageBoxImage.Question);
        if (answer != MessageBoxResult.OK)
        {
            _main.SetStatus("已取消写入 LiquiDock 图标。");
            return;
        }

        var result = _main.Core.DockIcons.Apply(pack);
        if (!result.Applied)
        {
            IconSummary = result.Message;
            _main.SetStatus("写入 Dock 图标失败：" + result.Message);
            return;
        }

        IconSummary = result.Message;
        _main.SetStatus(
            $"已更新 {result.ChangedCount} 个 LiquiDock 项的图标；备份 {Path.GetFileName(result.BackupPath ?? string.Empty)}。");
    }

    private void OpenIcons() => Open(_main.Core.Paths.IconsDirectory);

    private void Open(string path)
    {
        try
        {
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            _main.Core.Log.Warn("打开路径失败：" + path, ex);
            _main.SetStatus("打开目录失败：" + ex.Message);
        }
    }

    private static string AdapterStateText(ComponentConfigPreview preview)
    {
        return preview.State switch
        {
            ComponentConfigState.NotInstalled => "未安装",
            ComponentConfigState.FileMissing => "配置未生成",
            ComponentConfigState.ComponentRunning => "需先退出",
            ComponentConfigState.InvalidJson => "配置无法解析",
            ComponentConfigState.Unsupported => "不支持",
            _ => preview.ChangedCount > 0 ? $"可同步 {preview.ChangedCount} 项" : "已一致",
        };
    }

    private ThemeDocument Theme => _main.Theme;

    private void SetTheme(Action<ThemeDocument> mutate)
    {
        mutate(_main.Theme);
        IsDirty = true;
        OnPropertyChanged(string.Empty);
        RefreshSummary();
    }

    private void Save()
    {
        var result = ThemeValidator.Validate(_main.Theme);
        ShowIssues(result);

        if (!result.IsValid)
        {
            ValidationSummary = $"校验未通过：{result.ErrorCount} 个错误、{result.WarningCount} 个警告";
            _main.SetStatus("主题有错误，未保存。");
            return;
        }

        try
        {
            _main.Core.ThemeStore.Save(_main.Theme);
            IsDirty = false;
            ValidationSummary = result.WarningCount == 0
                ? "校验通过，已保存"
                : $"已保存，有 {result.WarningCount} 个提示";
            _main.RefreshThemeState();
            _main.SetStatus("主题已保存到 theme.json。");
        }
        catch (Exception ex)
        {
            _main.Core.Log.Error("保存主题失败", ex);
            ValidationSummary = "保存失败：" + ex.Message;
        }
    }

    private void Import()
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = "导入 MacLike 主题",
            Filter = "主题 JSON (*.json)|*.json|所有文件 (*.*)|*.*",
            CheckFileExists = true,
        };

        if (dialog.ShowDialog() != true)
        {
            return;
        }

        var inspected = _main.Core.ThemeImport.Inspect(dialog.FileName);
        ShowIssues(inspected.Validation);

        if (!inspected.Validation.IsValid)
        {
            ValidationSummary = $"导入校验未通过：{inspected.Validation.ErrorCount} 个错误、{inspected.Validation.WarningCount} 个警告";
            _main.SetStatus("导入主题校验未通过，未写入。");
            return;
        }

        var name = inspected.Theme?.Name ?? "未命名主题";
        var answer = System.Windows.MessageBox.Show(
            $"将导入「{name}」并覆盖当前 theme.json。\n\n当前文件会先备份成 .bak-时间戳；校验有 {inspected.Validation.WarningCount} 个提示。确定继续？",
            "导入主题",
            MessageBoxButton.OKCancel,
            MessageBoxImage.Question);
        if (answer != MessageBoxResult.OK)
        {
            ValidationSummary = "已取消导入。";
            return;
        }

        var applied = _main.Core.ThemeImport.Apply(inspected);
        ShowIssues(applied.Validation);
        if (!applied.Imported)
        {
            ValidationSummary = "导入失败：" + applied.Message;
            _main.SetStatus(ValidationSummary);
            return;
        }

        _main.ReloadThemeFromDisk();
        IsDirty = false;
        ValidationSummary = applied.BackupPath is null
            ? "已导入；当前没有旧主题文件可备份"
            : $"已导入，旧主题备份：{Path.GetFileName(applied.BackupPath)}";
        _main.SetStatus($"已导入主题：{applied.Theme?.Name}");
    }

    private void ImportPack()
    {
        var dialog = new Microsoft.Win32.OpenFolderDialog
        {
            Title = "导入 MacLike 主题包",
            Multiselect = false,
        };
        if (dialog.ShowDialog() != true)
        {
            return;
        }

        ImportPackPath(dialog.FolderName);
    }

    private void ImportPackArchive()
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = "导入 MacLike 主题包 zip",
            Filter = "主题包 zip (*.zip)|*.zip|所有文件 (*.*)|*.*",
            CheckFileExists = true,
        };
        if (dialog.ShowDialog() != true)
        {
            return;
        }

        ImportPackPath(dialog.FileName);
    }

    private void ImportPackPath(string path)
    {
        var inspected = _main.Core.ThemePackImport.Inspect(path);
        ShowIssues(inspected.Validation);
        if (!inspected.Validation.IsValid)
        {
            _main.Core.ThemePackImport.Cleanup(inspected);
            ValidationSummary = $"主题包校验未通过：{inspected.Validation.ErrorCount} 个错误、{inspected.Validation.WarningCount} 个警告";
            _main.SetStatus("主题包校验未通过，未写入。");
            return;
        }

        var iconText = inspected.SourceIconPackId is null
            ? "不含图标资源"
            : $"含图标包「{inspected.SourceIconPackId}」（{inspected.IconPackFileCount} 个文件，将安装为「{inspected.IconPackId}」）";
        var answer = System.Windows.MessageBox.Show(
            $"将导入主题「{inspected.ThemeImport.Theme?.Name ?? "未命名"}」。\n\n" +
            $"来源：{inspected.SourcePackPath}\n" +
            $"图标：{iconText}\n" +
            "当前 theme.json 会先备份成 .bak-时间戳；主题包里的图标资源会复制到本地 icons，不会执行包内命令。确定继续？",
            "导入主题包",
            MessageBoxButton.OKCancel,
            MessageBoxImage.Question);
        if (answer != MessageBoxResult.OK)
        {
            _main.Core.ThemePackImport.Cleanup(inspected);
            ValidationSummary = "已取消导入主题包。";
            return;
        }

        var applied = _main.Core.ThemePackImport.Apply(inspected);
        ShowIssues(applied.Validation);
        if (!applied.ThemeImported)
        {
            ValidationSummary = applied.Message;
            _main.SetStatus("主题包导入失败：" + applied.Message);
            return;
        }

        _main.ReloadThemeFromDisk();
        IsDirty = false;
        ProfileName = Theme.Name;
        RefreshIconPacks();
        if (applied.IconPackId is not null)
        {
            SelectedIconPack = IconPacks.FirstOrDefault(p => p.Id == applied.IconPackId);
        }

        var backupText = applied.ThemeImport.BackupPath is null
            ? "当前没有旧主题可备份"
            : "旧主题备份：" + Path.GetFileName(applied.ThemeImport.BackupPath);
        ValidationSummary = applied.Message + " " + backupText;
        _main.SetStatus(applied.Imported
            ? $"主题包已导入：{Theme.Name}"
            : "主题已导入，但图标包安装失败。");
    }

    private void ExportTheme()
    {
        try
        {
            var iconPack = SelectedIconPack is null
                ? null
                : new ThemePackIconPack(SelectedIconPack.Id, SelectedIconPack.Directory, SelectedIconPack.Sizes);
            var result = _main.Core.Exporter.Export(_main.Resolved, _main.States, iconPack: iconPack);
            ValidationSummary = result.IconPackId is null
                ? "主题包已导出：" + result.Directory
                : $"主题包已导出（含图标包 {result.IconPackId}，共 {result.TotalFileCount} 个文件）：{result.Directory}";
            _main.SetStatus(result.IconPackId is null
                ? $"主题包已导出（{result.Files.Count} 个文件）。"
                : $"主题包已导出（含图标包 {result.IconPackId}，{result.IconPackFileCount} 个图标资源）。");
        }
        catch (Exception ex)
        {
            _main.Core.Log.Error("导出主题包失败", ex);
            ValidationSummary = "导出失败：" + ex.Message;
            _main.SetStatus(ValidationSummary);
        }
    }

    private void ExportThemeZip()
    {
        try
        {
            var iconPack = SelectedIconPack is null
                ? null
                : new ThemePackIconPack(SelectedIconPack.Id, SelectedIconPack.Directory, SelectedIconPack.Sizes);
            var result = _main.Core.Exporter.ExportZip(_main.Resolved, _main.States, iconPack: iconPack);
            ValidationSummary = $"主题包 zip 已导出：{result.FilePath}（{result.EntryCount} 个文件，{result.SizeBytes / 1024.0:0.0} KB）";
            _main.SetStatus(result.IconPackId is null
                ? $"主题包 zip 已导出（{result.EntryCount} 个文件）。"
                : $"主题包 zip 已导出（含图标包 {result.IconPackId}）。");
        }
        catch (Exception ex)
        {
            _main.Core.Log.Error("导出 zip 主题包失败", ex);
            ValidationSummary = "导出 zip 失败：" + ex.Message;
            _main.SetStatus(ValidationSummary);
        }
    }

    private void ShowIssues(ValidationResult result)
    {
        Issues.Clear();
        foreach (var issue in result.Issues)
        {
            Issues.Add(issue);
        }
    }

    private void Reset()
    {
        var answer = System.Windows.MessageBox.Show("恢复默认主题会覆盖当前 theme.json，确定吗？", "恢复默认",
            MessageBoxButton.OKCancel, MessageBoxImage.Warning);
        if (answer != MessageBoxResult.OK)
        {
            return;
        }

        _main.Core.ThemeStore.Save(ThemeDocument.CreateDefault());
        _main.ReloadThemeFromDisk();
        _main.SetStatus("已恢复默认主题。");
    }
}


