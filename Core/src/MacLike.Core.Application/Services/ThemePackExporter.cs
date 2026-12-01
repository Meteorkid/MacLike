using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.Json;
using MacLike.Core.Application.Abstractions;
using MacLike.Core.Application.Paths;
using MacLike.Core.Domain.Components;

namespace MacLike.Core.Application.Services;

public sealed record ThemePackIconPack(
    string Id,
    string Directory,
    IReadOnlyList<int> Sizes);

public sealed class ThemePackArchiveResult
{
    public required string FilePath { get; init; }

    public required long SizeBytes { get; init; }

    public required int EntryCount { get; init; }

    public string? IconPackId { get; init; }

    public int IconPackFileCount { get; init; }
}

public sealed class ThemePackResult
{
    public required string Directory { get; init; }

    public required IReadOnlyList<string> Files { get; init; }

    public string PrimaryFile => Files.FirstOrDefault() ?? string.Empty;

    public string? IconPackId { get; init; }

    public int IconPackFileCount { get; init; }

    public IReadOnlyList<string> IconPackFiles { get; init; } = Array.Empty<string>();

    public int TotalFileCount => Files.Count + IconPackFileCount;
}

/// <summary>
/// 主题包导出：把一份主题翻译成"给人看也给人用"的物料。
/// 只写文件，不改系统；第三方的私有配置格式不猜测，统一给建议值和步骤。
/// </summary>
public sealed class ThemePackExporter
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    private readonly IFileSystem _fileSystem;
    private readonly AppPaths _paths;
    private readonly ILogService _log;

    public ThemePackExporter(IFileSystem fileSystem, AppPaths paths, ILogService log)
    {
        _fileSystem = fileSystem ?? throw new ArgumentNullException(nameof(fileSystem));
        _paths = paths ?? throw new ArgumentNullException(nameof(paths));
        _log = log ?? throw new ArgumentNullException(nameof(log));
    }

    public ThemePackResult Export(
        ResolvedTheme resolved,
        IReadOnlyList<ComponentState> components,
        string? outputRoot = null,
        ThemePackIconPack? iconPack = null)
    {
        ArgumentNullException.ThrowIfNull(resolved);
        ArgumentNullException.ThrowIfNull(components);
        ValidateIconPack(iconPack);

        var root = string.IsNullOrWhiteSpace(outputRoot) ? _paths.ExportsDirectory : outputRoot!;
        var stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
        var dir = Path.Combine(root, "maclike-" + stamp);
        _fileSystem.EnsureDirectory(dir);

        var written = new List<string>();
        var theme = resolved.Theme;

        WriteJson(dir, "theme.json", theme, written);
        WriteJson(dir, "hints.json", resolved.ComponentHints, written);
        WriteText(dir, "windhawk.md", BuildWindhawkGuide(resolved), written);
        WriteText(dir, "apply.md", BuildApplyGuide(resolved, components, iconPack), written);
        WriteText(dir, "components.csv", BuildComponentsCsv(components), written);

        var iconFiles = CopyIconPack(dir, iconPack);

        var iconPackManifest = iconPack is null
            ? null
            : new
            {
                id = iconPack.Id,
                directory = "icons/" + iconPack.Id,
                sizes = iconPack.Sizes,
                fileCount = iconFiles.Count,
            };
        var manifest = new
        {
            schema = 1,
            generatedAt = DateTimeOffset.Now.ToString("O", CultureInfo.InvariantCulture),
            themeName = theme.Name,
            dockProvider = resolved.DockProviderId,
            animationMs = resolved.AnimationMs,
            files = written.Select(Path.GetFileName).Append("pack.json").ToArray(),
            iconPack = iconPackManifest,
        };
        WriteJson(dir, "pack.json", manifest, written);

        _log.Info($"主题包已导出：{dir}" + (iconPack is null ? string.Empty : $"（含图标包 {iconPack.Id}）"));
        return new ThemePackResult
        {
            Directory = dir,
            Files = written,
            IconPackId = iconPack?.Id,
            IconPackFileCount = iconFiles.Count,
            IconPackFiles = iconFiles,
        };
    }

    /// <summary>
    /// 导出 zip 主题包：先在临时目录生成同样的目录结构，再压缩为单个 .zip。
    /// 临时目录始终清理；zip 内不含可执行文件，可直接交给 pack import。
    /// </summary>
    public ThemePackArchiveResult ExportZip(
        ResolvedTheme resolved,
        IReadOnlyList<ComponentState> components,
        string? outputRoot = null,
        ThemePackIconPack? iconPack = null)
    {
        ArgumentNullException.ThrowIfNull(resolved);
        ArgumentNullException.ThrowIfNull(components);
        ValidateIconPack(iconPack);

        var root = string.IsNullOrWhiteSpace(outputRoot) ? _paths.ExportsDirectory : outputRoot!;
        _fileSystem.EnsureDirectory(root);

        var stagingRoot = Path.Combine(
            Path.GetTempPath(),
            "MacLike",
            "export-zip",
            "pack-" + Guid.NewGuid().ToString("N"));
        try
        {
            var pack = Export(resolved, components, stagingRoot, iconPack);
            var archiveBaseName = Path.GetFileName(pack.Directory);
            var archivePath = AllocateArchivePath(root, archiveBaseName);
            ZipFile.CreateFromDirectory(
                pack.Directory,
                archivePath,
                CompressionLevel.Optimal,
                includeBaseDirectory: false);

            var sizeBytes = new FileInfo(archivePath).Length;
            var entryCount = pack.Files.Count + pack.IconPackFileCount;
            _log.Info($"主题包 zip 已导出：{archivePath}（{entryCount} 个文件，{sizeBytes} bytes）");
            return new ThemePackArchiveResult
            {
                FilePath = archivePath,
                SizeBytes = sizeBytes,
                EntryCount = entryCount,
                IconPackId = iconPack?.Id,
                IconPackFileCount = pack.IconPackFileCount,
            };
        }
        finally
        {
            try
            {
                if (Directory.Exists(stagingRoot))
                {
                    Directory.Delete(stagingRoot, recursive: true);
                }
            }
            catch (Exception ex)
            {
                _log.Warn("清理主题包 zip 临时目录失败：" + stagingRoot, ex);
            }
        }
    }

    private static string AllocateArchivePath(string root, string baseName)
    {
        var candidate = Path.Combine(root, baseName + ".zip");
        var suffix = 2;
        while (File.Exists(candidate))
        {
            candidate = Path.Combine(root, $"{baseName}-{suffix}.zip");
            suffix++;
        }

        return candidate;
    }

    private void ValidateIconPack(ThemePackIconPack? iconPack)
    {
        if (iconPack is null)
        {
            return;
        }

        var id = (iconPack.Id ?? string.Empty).Trim();
        if (id.Length == 0 || !string.Equals(id, Path.GetFileName(id), StringComparison.Ordinal))
        {
            throw new ArgumentException("图标包 id 不能为空，也不能包含路径分隔符。", nameof(iconPack));
        }

        if (!_fileSystem.DirectoryExists(iconPack.Directory))
        {
            throw new DirectoryNotFoundException("找不到图标包目录：" + iconPack.Directory);
        }

        if (!_fileSystem.FileExists(Path.Combine(iconPack.Directory, "manifest.json")))
        {
            throw new FileNotFoundException("图标包缺少 manifest.json。", Path.Combine(iconPack.Directory, "manifest.json"));
        }
    }

    private List<string> CopyIconPack(string dir, ThemePackIconPack? iconPack)
    {
        var copied = new List<string>();
        if (iconPack is null)
        {
            return copied;
        }

        var id = (iconPack.Id ?? string.Empty).Trim();
        var source = iconPack.Directory;
        var sourceFiles = _fileSystem.EnumerateFiles(source, "*", recursive: true);
        if (sourceFiles.Count == 0)
        {
            throw new InvalidOperationException("图标包目录为空：" + source);
        }

        var destinationRoot = Path.Combine(dir, "icons", id);
        foreach (var file in sourceFiles)
        {
            var relative = Path.GetRelativePath(source, file);
            if (string.IsNullOrWhiteSpace(relative) ||
                relative.StartsWith("..", StringComparison.Ordinal) ||
                Path.IsPathRooted(relative))
            {
                throw new InvalidOperationException("图标包包含非法路径：" + file);
            }

            var destination = Path.Combine(destinationRoot, relative);
            var parent = Path.GetDirectoryName(destination);
            if (parent is not null)
            {
                _fileSystem.EnsureDirectory(parent);
            }

            _fileSystem.WriteAllBytes(destination, _fileSystem.ReadAllBytes(file));
            copied.Add(destination);
        }

        return copied;
    }

    private void WriteJson(string dir, string fileName, object payload, List<string> written)
    {
        var path = Path.Combine(dir, fileName);
        _fileSystem.WriteAllText(path, JsonSerializer.Serialize(payload, JsonOptions));
        written.Add(path);
    }

    private void WriteText(string dir, string fileName, string content, List<string> written)
    {
        var path = Path.Combine(dir, fileName);
        _fileSystem.WriteAllText(path, content);
        written.Add(path);
    }

    private static string BuildWindhawkGuide(ResolvedTheme resolved)
    {
        var sb = new StringBuilder();
        sb.AppendLine("# Windhawk 模组清单");
        sb.AppendLine();
        sb.AppendLine($"主题：**{resolved.Theme.Name}**　Dock：**{resolved.DockProviderName}**");
        sb.AppendLine();
        sb.AppendLine("在 Windhawk 左侧 **Explore mods** 搜索安装，装完点齿轮按下面的值设置：");
        sb.AppendLine();
        sb.AppendLine("| 模组 | 作用 | 本主题建议 |");
        sb.AppendLine("|---|---|---|");

        if (resolved.RequiredComponentIds.Contains("windhawk"))
        {
            var hint = resolved.ComponentHints.TryGetValue("windhawk", out var h) ? h : string.Empty;
            sb.AppendLine($"| Mac Island & Dock (`mac-island-dock`) | 顶部菜单栏 + Dock | {hint} |");
            sb.AppendLine($"| MacOS Minimize Animation (`macos-minimize-animation`) | 精灵最小化 | 时长 {resolved.AnimationMs}ms |");
        }

        sb.AppendLine("| macOS Gestures - Mission Control (`macos-gestures-mission-control`) | 三指上滑查看所有窗口 | 触控板用户必装；装完关掉系统三指手势 |");
        sb.AppendLine("| Mac-style Text Navigation (`mac-text-keys`) | Ctrl/Alt + 方向键跳行跳词 | 默认即可 |");
        sb.AppendLine();
        sb.AppendLine("> 冲突提醒：`mac-island-dock`、`macos-style-dock`、`taskbar-on-top` 只能启用一个。");
        return sb.ToString();
    }

    private static string BuildApplyGuide(
        ResolvedTheme resolved,
        IReadOnlyList<ComponentState> components,
        ThemePackIconPack? iconPack)
    {
        var theme = resolved.Theme;
        var sb = new StringBuilder();
        sb.AppendLine($"# MacLike 主题包 · {theme.Name}");
        sb.AppendLine();
        sb.AppendLine($"生成时间：{DateTime.Now:yyyy-MM-dd HH:mm}");
        sb.AppendLine();

        sb.AppendLine("## 设计参数");
        sb.AppendLine();
        sb.AppendLine($"- 强调色：`{theme.Appearance.Accent}`");
        sb.AppendLine($"- 圆角：{theme.Appearance.CornerRadius}px　模糊：{theme.Appearance.Blur}　字体：{theme.Appearance.Font}");
        sb.AppendLine($"- Dock：{resolved.DockProviderName}，位置 {theme.Dock.Position}，高度 {theme.Dock.Height}px，图标 {theme.Dock.IconSize}px，放大 {theme.Dock.Magnify:0.00}×");
        sb.AppendLine($"- 菜单栏：{(theme.MenuBar.Enabled ? $"开（{theme.MenuBar.Height}px）" : "关")}");
        sb.AppendLine($"- 最小化：{theme.Motion.Minimize}，{theme.Motion.DurationMs}ms，{theme.Motion.Easing}");
        sb.AppendLine();

        sb.AppendLine("## 应用顺序");
        sb.AppendLine();
        sb.AppendLine("1. 装核心组件（Windhawk + AltSnap），见 `windhawk.md`");
        sb.AppendLine($"2. 装 Dock：{resolved.DockProviderName}，按上面的数值设置");
        sb.AppendLine("3. 只保留一个 Dock 在跑，其余停止并取消开机自启");
        sb.AppendLine("4. 打开 MacLike Core，「体检」确认没有冲突");
        sb.AppendLine();

        if (iconPack is not null)
        {
            sb.AppendLine("## 图标包");
            sb.AppendLine();
            sb.AppendLine($"- 名称：`{iconPack.Id}`");
            sb.AppendLine($"- 目录：`icons/{iconPack.Id}/`（16–1024 PNG + `icon.ico` + `manifest.json`）");
            sb.AppendLine("- 用途：支持自定义图标的 Dock / 工具可以手动指向这些 PNG 或 ICO。");
            sb.AppendLine("- 边界：本包不自动替换系统图标，也不写第三方 Dock 的私有配置。");
            sb.AppendLine();
        }

        sb.AppendLine("## 组件建议值");
        sb.AppendLine();
        sb.AppendLine("| 组件 | 建议 |");
        sb.AppendLine("|---|---|");
        foreach (var pair in resolved.ComponentHints.OrderBy(p => p.Key, StringComparer.OrdinalIgnoreCase))
        {
            sb.AppendLine($"| {pair.Key} | {pair.Value} |");
        }

        sb.AppendLine();
        sb.AppendLine("## 导出时的组件状态");
        sb.AppendLine();
        sb.AppendLine("| 组件 | 已装 | 运行 | 自启 |");
        sb.AppendLine("|---|---|---|---|");
        foreach (var c in components)
        {
            sb.AppendLine($"| {c.Name} | {(c.Installed ? "是" : "否")} | {(c.Running ? "是" : "否")} | {(c.StartupEnabled ? "是" : "否")} |");
        }

        sb.AppendLine();
        sb.AppendLine("_本包由 MacLike Core 生成，只含配置、说明和可选图标资源，不含任何可执行文件。_");
        return sb.ToString();
    }

    private static string BuildComponentsCsv(IReadOnlyList<ComponentState> components)
    {
        var sb = new StringBuilder();
        sb.AppendLine("id,name,group,installed,running,startup,path");
        foreach (var c in components)
        {
            sb.AppendLine(string.Join(",",
                Csv(c.Id), Csv(c.Name), c.Group.ToString(),
                c.Installed ? "1" : "0", c.Running ? "1" : "0", c.StartupEnabled ? "1" : "0",
                Csv(c.ResolvedPath)));
        }

        return sb.ToString();
    }

    private static string Csv(string value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return string.Empty;
        }

        return value.Contains(',') || value.Contains('"')
            ? '"' + value.Replace("\"", "\"\"") + '"'
            : value;
    }
}
