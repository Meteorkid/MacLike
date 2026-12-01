using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using MacLike.Core.Application.Abstractions;
using MacLike.Core.Domain.Common;
using MacLike.Core.Domain.Theme;

namespace MacLike.Core.Application.Services;

public sealed class ThemeImportResult
{
    public required ValidationResult Validation { get; init; }

    public required string SourcePath { get; init; }

    public ThemeDocument? Theme { get; init; }

    public bool Imported { get; init; }

    public string? BackupPath { get; init; }

    public string Message { get; init; } = string.Empty;
}

/// <summary>
/// 主题导入：外部 theme.json 先解析、再校验、最后原子写入。
/// 写入前把当前 theme.json 备份成 .bak-时间戳，导入失败不会覆盖原配置。
/// </summary>
public sealed class ThemeImportService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
    };

    private readonly IFileSystem _fileSystem;
    private readonly IThemeStore _themeStore;
    private readonly ILogService _log;

    public ThemeImportService(IFileSystem fileSystem, IThemeStore themeStore, ILogService log)
    {
        _fileSystem = fileSystem ?? throw new ArgumentNullException(nameof(fileSystem));
        _themeStore = themeStore ?? throw new ArgumentNullException(nameof(themeStore));
        _log = log ?? throw new ArgumentNullException(nameof(log));
    }

    /// <summary>只读解析 + 校验，不写任何文件。CLI 的预览和 UI 的确认框都先走这里。</summary>
    public ThemeImportResult Inspect(string sourcePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourcePath);

        if (!_fileSystem.FileExists(sourcePath))
        {
            return new ThemeImportResult
            {
                SourcePath = sourcePath,
                Validation = new ValidationResult().Add(
                    "THEME_IMPORT_MISSING", Severity.Error, "$", "找不到要导入的 theme.json。"),
                Message = "文件不存在",
            };
        }

        ThemeDocument? theme;
        try
        {
            var json = _fileSystem.ReadAllText(sourcePath);
            theme = JsonSerializer.Deserialize<ThemeDocument>(json, JsonOptions);
        }
        catch (Exception ex)
        {
            _log.Warn("导入主题解析失败", ex);
            return new ThemeImportResult
            {
                SourcePath = sourcePath,
                Validation = new ValidationResult().Add(
                    "THEME_IMPORT_JSON", Severity.Error, "$", "JSON 解析失败：" + ex.Message),
                Message = "JSON 解析失败",
            };
        }

        var validation = ThemeValidator.Validate(theme);
        return new ThemeImportResult
        {
            SourcePath = sourcePath,
            Theme = theme,
            Validation = validation,
            Message = validation.IsValid ? "校验通过" : "校验未通过",
        };
    }

    /// <summary>把已通过校验的导入结果写入 theme.json；旧文件先备份。</summary>
    public ThemeImportResult Apply(ThemeImportResult inspected)
    {
        ArgumentNullException.ThrowIfNull(inspected);

        if (!inspected.Validation.IsValid || inspected.Theme is null)
        {
            return inspected;
        }

        var backupPath = TryBackupCurrent();
        if (backupPath is null && _fileSystem.FileExists(_themeStore.ThemeFilePath))
        {
            return new ThemeImportResult
            {
                SourcePath = inspected.SourcePath,
                Theme = inspected.Theme,
                Validation = inspected.Validation,
                Message = "备份当前主题失败，已取消导入（不会覆盖原配置）。",
            };
        }

        try
        {
            _themeStore.Save(inspected.Theme);
            _log.Info($"主题已导入：{inspected.SourcePath} → {_themeStore.ThemeFilePath}，备份：{backupPath ?? "无"}");
            return new ThemeImportResult
            {
                SourcePath = inspected.SourcePath,
                Theme = inspected.Theme,
                Validation = inspected.Validation,
                Imported = true,
                BackupPath = backupPath,
                Message = "导入成功",
            };
        }
        catch (Exception ex)
        {
            _log.Error("导入主题写入失败", ex);
            return new ThemeImportResult
            {
                SourcePath = inspected.SourcePath,
                Theme = inspected.Theme,
                Validation = inspected.Validation,
                BackupPath = backupPath,
                Message = "写入失败：" + ex.Message,
            };
        }
    }

    private string? TryBackupCurrent()
    {
        var currentPath = _themeStore.ThemeFilePath;
        if (!_fileSystem.FileExists(currentPath))
        {
            return null;
        }

        try
        {
            var backupPath = currentPath + ".bak-" + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff");
            _fileSystem.WriteAllText(backupPath, _fileSystem.ReadAllText(currentPath));
            return backupPath;
        }
        catch (Exception ex)
        {
            _log.Warn("备份当前主题失败", ex);
            return null;
        }
    }
}
