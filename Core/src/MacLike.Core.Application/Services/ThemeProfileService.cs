using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using MacLike.Core.Application.Abstractions;
using MacLike.Core.Domain.Common;
using MacLike.Core.Domain.Theme;

namespace MacLike.Core.Application.Services;

public sealed class ThemeProfileInfo
{
    public required string Id { get; init; }

    public required string Name { get; init; }

    public required string FilePath { get; init; }

    public required bool Valid { get; init; }

    public required string Summary { get; init; }

    public string DisplayName => $"{Name}（{Id}）";
}

public sealed class ThemeProfileSaveResult
{
    public required string Name { get; init; }

    public required string FilePath { get; init; }

    public required bool Saved { get; init; }

    public required string Message { get; init; }

    public ThemeProfileInfo? Profile { get; init; }
}

public sealed class ThemeProfileInspectResult
{
    public required string Requested { get; init; }

    public required string FilePath { get; init; }

    public ThemeProfileInfo? Profile { get; init; }

    public ThemeDocument? Theme { get; init; }

    public required ValidationResult Validation { get; init; }

    public string Message { get; init; } = string.Empty;
}

public sealed class ThemeProfileApplyResult
{
    public required string Name { get; init; }

    public required string FilePath { get; init; }

    public required bool Applied { get; init; }

    public required string Message { get; init; }

    public string? BackupPath { get; init; }
}

/// <summary>
/// 主题档案：在 %LOCALAPPDATA%\MacLike\profiles 下保存多套 theme.json。
/// 保存前校验，应用前再次校验并把当前 theme.json 备份成 .bak-时间戳。
/// </summary>
public sealed class ThemeProfileService
{
    private const int MaxNameLength = 48;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented = true,
    };

    private readonly IFileSystem _fileSystem;
    private readonly IThemeStore _themeStore;
    private readonly ILogService _log;

    public ThemeProfileService(
        IFileSystem fileSystem,
        IThemeStore themeStore,
        ILogService log,
        string profilesDirectory)
    {
        _fileSystem = fileSystem ?? throw new ArgumentNullException(nameof(fileSystem));
        _themeStore = themeStore ?? throw new ArgumentNullException(nameof(themeStore));
        _log = log ?? throw new ArgumentNullException(nameof(log));
        ProfileDirectory = profilesDirectory ?? throw new ArgumentNullException(nameof(profilesDirectory));
        _fileSystem.EnsureDirectory(ProfileDirectory);
    }

    public string ProfileDirectory { get; }

    public string GetPathForName(string name) => BuildPath(name);

    public IReadOnlyList<ThemeProfileInfo> List()
    {
        var files = ProfileFiles();
        var result = new List<ThemeProfileInfo>();
        foreach (var file in files)
        {
            result.Add(ReadInfo(file));
        }

        return result.OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    public ThemeProfileInspectResult Inspect(string idOrName)
    {
        var path = ResolveExisting(idOrName);
        if (path is null)
        {
            return new ThemeProfileInspectResult
            {
                Requested = idOrName,
                FilePath = BuildPath(idOrName),
                Validation = new ValidationResult().Add(
                    "PROFILE_MISSING", Severity.Error, "$", "找不到这个主题档案。"),
                Message = "档案不存在",
            };
        }

        var info = ReadInfo(path);
        try
        {
            var theme = JsonSerializer.Deserialize<ThemeDocument>(_fileSystem.ReadAllText(path), JsonOptions);
            var validation = ThemeValidator.Validate(theme);
            return new ThemeProfileInspectResult
            {
                Requested = idOrName,
                FilePath = path,
                Profile = info,
                Theme = theme,
                Validation = validation,
                Message = validation.IsValid ? "校验通过" : "校验未通过",
            };
        }
        catch (Exception ex)
        {
            _log.Warn("读取主题档案失败：" + path, ex);
            return new ThemeProfileInspectResult
            {
                Requested = idOrName,
                FilePath = path,
                Profile = info,
                Validation = new ValidationResult().Add(
                    "PROFILE_JSON", Severity.Error, "$", "JSON 解析失败：" + ex.Message),
                Message = "JSON 解析失败",
            };
        }
    }

    public ThemeProfileSaveResult Save(string name, ThemeDocument theme, bool overwrite = false)
    {
        ArgumentNullException.ThrowIfNull(theme);
        var cleanName = (name ?? string.Empty).Trim();
        if (cleanName.Length == 0)
        {
            return NotSaved(cleanName, BuildPath(cleanName), "档案名称不能为空。");
        }

        var clone = theme.Clone();
        clone.Name = cleanName;
        var validation = ThemeValidator.Validate(clone);
        if (!validation.IsValid)
        {
            return NotSaved(cleanName, BuildPath(cleanName),
                "主题校验未通过：" + validation.Issues.FirstOrDefault()?.Message);
        }

        var path = BuildPath(cleanName);
        if (_fileSystem.FileExists(path) && !overwrite)
        {
            return NotSaved(cleanName, path, "同名档案已存在；确认覆盖后再保存。");
        }

        try
        {
            _fileSystem.EnsureDirectory(ProfileDirectory);
            _fileSystem.WriteAllText(path, JsonSerializer.Serialize(clone, JsonOptions));
            _log.Info($"主题档案已保存：{path}");
            return new ThemeProfileSaveResult
            {
                Name = cleanName,
                FilePath = path,
                Saved = true,
                Message = "档案已保存。",
                Profile = ReadInfo(path),
            };
        }
        catch (Exception ex)
        {
            _log.Error("保存主题档案失败", ex);
            return NotSaved(cleanName, path, "保存失败：" + ex.Message);
        }
    }

    public ThemeProfileApplyResult Apply(ThemeProfileInspectResult inspected)
    {
        ArgumentNullException.ThrowIfNull(inspected);

        if (!inspected.Validation.IsValid || inspected.Profile is null)
        {
            return new ThemeProfileApplyResult
            {
                Name = inspected.Profile?.Name ?? inspected.Requested,
                FilePath = inspected.FilePath,
                Applied = false,
                Message = "档案未通过校验，未应用。",
            };
        }

        var fresh = Inspect(inspected.Profile.Id);
        if (!fresh.Validation.IsValid || fresh.Theme is null || fresh.Profile is null)
        {
            return new ThemeProfileApplyResult
            {
                Name = inspected.Profile.Name,
                FilePath = inspected.FilePath,
                Applied = false,
                Message = "档案在应用前校验失败，未应用。",
            };
        }

        string? backupPath = null;
        var currentPath = _themeStore.ThemeFilePath;
        if (_fileSystem.FileExists(currentPath))
        {
            try
            {
                backupPath = currentPath + ".bak-" + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff");
                _fileSystem.WriteAllText(backupPath, _fileSystem.ReadAllText(currentPath));
            }
            catch (Exception ex)
            {
                _log.Warn("应用档案前备份当前主题失败", ex);
                return new ThemeProfileApplyResult
                {
                    Name = fresh.Profile.Name,
                    FilePath = fresh.FilePath,
                    Applied = false,
                    Message = "备份当前 theme.json 失败，已取消应用。",
                };
            }
        }

        try
        {
            _themeStore.Save(fresh.Theme);
            _log.Info($"主题档案已应用：{fresh.Profile.Name}（{fresh.FilePath}），备份：{backupPath ?? "无"}");
            return new ThemeProfileApplyResult
            {
                Name = fresh.Profile.Name,
                FilePath = fresh.FilePath,
                Applied = true,
                Message = backupPath is null
                    ? "已应用档案；当前没有 theme.json 可备份。"
                    : $"已应用档案；旧主题备份：{Path.GetFileName(backupPath)}",
                BackupPath = backupPath,
            };
        }
        catch (Exception ex)
        {
            _log.Error("应用主题档案失败", ex);
            return new ThemeProfileApplyResult
            {
                Name = fresh.Profile.Name,
                FilePath = fresh.FilePath,
                Applied = false,
                Message = "写入 theme.json 失败：" + ex.Message,
                BackupPath = backupPath,
            };
        }
    }

    public bool Delete(string idOrName)
    {
        var path = ResolveExisting(idOrName);
        if (path is null)
        {
            return false;
        }

        try
        {
            _fileSystem.DeleteFile(path);
            _log.Info($"主题档案已删除：{path}");
            return true;
        }
        catch (Exception ex)
        {
            _log.Error("删除主题档案失败", ex);
            return false;
        }
    }

    private ThemeProfileInfo ReadInfo(string path)
    {
        var id = Path.GetFileNameWithoutExtension(path);
        try
        {
            var theme = JsonSerializer.Deserialize<ThemeDocument>(_fileSystem.ReadAllText(path), JsonOptions);
            var validation = ThemeValidator.Validate(theme);
            return new ThemeProfileInfo
            {
                Id = id,
                Name = theme?.Name ?? id,
                FilePath = path,
                Valid = validation.IsValid,
                Summary = validation.IsValid
                    ? $"Dock {theme!.Targets.DockProvider} · {theme.Dock.Height}px · 图标 {theme.Dock.IconSize}px"
                    : "档案校验未通过",
            };
        }
        catch (Exception ex)
        {
            _log.Warn("读取主题档案失败：" + path, ex);
            return new ThemeProfileInfo
            {
                Id = id,
                Name = id,
                FilePath = path,
                Valid = false,
                Summary = "JSON 解析失败",
            };
        }
    }

    private string? ResolveExisting(string idOrName)
    {
        if (string.IsNullOrWhiteSpace(idOrName))
        {
            return null;
        }

        var requested = idOrName.Trim();
        var normalized = NormalizeId(requested);
        foreach (var file in ProfileFiles())
        {
            var id = Path.GetFileNameWithoutExtension(file);
            if (string.Equals(id, normalized, StringComparison.OrdinalIgnoreCase))
            {
                return file;
            }

            var info = ReadInfo(file);
            if (string.Equals(info.Name, requested, StringComparison.OrdinalIgnoreCase))
            {
                return file;
            }
        }

        return null;
    }

    private List<string> ProfileFiles()
        => _fileSystem.EnumerateFiles(ProfileDirectory, "*.json")
            .Where(path => string.Equals(Path.GetExtension(path), ".json", StringComparison.OrdinalIgnoreCase))
            .Where(path => !Path.GetFileName(path).Contains(".bak-", StringComparison.OrdinalIgnoreCase))
            .ToList();

    private string BuildPath(string name)
        => Path.Combine(ProfileDirectory, NormalizeId(name) + ".json");

    private static string NormalizeId(string name)
    {
        var trimmed = name.Trim();
        var sb = new StringBuilder(trimmed.Length);
        var lastDash = false;
        foreach (var c in trimmed)
        {
            if (char.IsLetterOrDigit(c) || c is '-' or '_')
            {
                sb.Append(c);
                lastDash = false;
            }
            else if (char.IsWhiteSpace(c) && !lastDash)
            {
                sb.Append('-');
                lastDash = true;
            }
        }

        var id = sb.ToString().Trim('-', '.');
        if (id.Length == 0)
        {
            id = "profile";
        }

        return id.Length > MaxNameLength ? id[..MaxNameLength].TrimEnd('-', '.') : id;
    }

    private ThemeProfileSaveResult NotSaved(string name, string path, string message)
        => new()
        {
            Name = name,
            FilePath = path,
            Saved = false,
            Message = message,
        };
}
