using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.Json;
using MacLike.Core.Application.Abstractions;
using MacLike.Core.Application.Paths;
using MacLike.Core.Domain.Common;
using MacLike.Core.Domain.Theme;

namespace MacLike.Core.Application.Services;

public sealed class ThemePackImportResult
{
    /// <summary>用户实际传入的目录或 zip 路径。</summary>
    public string SourcePackPath { get; init; } = string.Empty;

    /// <summary>实际用于解析的目录；zip 导入时是临时解压目录。</summary>
    public required string PackDirectory { get; init; }

    public required string ThemePath { get; init; }

    public required ThemeImportResult ThemeImport { get; init; }

    public required ValidationResult Validation { get; init; }

    public string? SourceIconPackId { get; init; }

    public string? IconPackId { get; init; }

    public string? IconPackDirectory { get; init; }

    public string? IconPackSourceDirectory { get; init; }

    public int IconPackFileCount { get; init; }

    public bool ThemeImported { get; init; }

    public bool Imported { get; init; }

    public string Message { get; init; } = string.Empty;

    /// <summary>zip 解压目录；目录主题包为空。调用方在结束预览/导入后应调用 Cleanup。</summary>
    public string? StagingDirectory { get; init; }

    public bool IsArchive => StagingDirectory is not null;
}

/// <summary>
/// 主题包导入：接受 Core 导出的目录结构，或包含同样结构的 .zip。
/// 先校验 theme.json 和可选的 icons/&lt;id&gt; 资源，再备份当前主题、写入 theme.json，
/// 最后把图标资源复制到本地 icons。不执行包内任何脚本或可执行文件。
/// </summary>
public sealed class ThemePackImportService
{
    private const int MaxArchiveEntries = 4096;
    private const long MaxArchiveUncompressedBytes = 256L * 1024 * 1024;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
    };

    private readonly IFileSystem _fileSystem;
    private readonly AppPaths _paths;
    private readonly ThemeImportService _themeImport;
    private readonly ILogService _log;

    public ThemePackImportService(
        IFileSystem fileSystem,
        AppPaths paths,
        ThemeImportService themeImport,
        ILogService log)
    {
        _fileSystem = fileSystem ?? throw new ArgumentNullException(nameof(fileSystem));
        _paths = paths ?? throw new ArgumentNullException(nameof(paths));
        _themeImport = themeImport ?? throw new ArgumentNullException(nameof(themeImport));
        _log = log ?? throw new ArgumentNullException(nameof(log));
    }

    public ThemePackImportResult Inspect(string packPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(packPath);

        var sourcePath = _fileSystem.ExpandPath(packPath.Trim());
        if (_fileSystem.DirectoryExists(sourcePath))
        {
            return InspectDirectory(sourcePath, sourcePath, stagingDirectory: null);
        }

        if (_fileSystem.FileExists(sourcePath) &&
            string.Equals(Path.GetExtension(sourcePath), ".zip", StringComparison.OrdinalIgnoreCase))
        {
            return InspectArchive(sourcePath);
        }

        return InvalidPath(sourcePath, "找不到主题包目录或 .zip 文件。");
    }

    public ThemePackImportResult Apply(ThemePackImportResult inspected)
    {
        ArgumentNullException.ThrowIfNull(inspected);

        try
        {
            return ApplyCore(inspected);
        }
        finally
        {
            Cleanup(inspected);
        }
    }

    /// <summary>删除 zip 导入产生的临时目录；目录主题包不受影响，重复调用安全。</summary>
    public void Cleanup(ThemePackImportResult result)
    {
        if (result is null || string.IsNullOrWhiteSpace(result.StagingDirectory))
        {
            return;
        }

        try
        {
            if (Directory.Exists(result.StagingDirectory))
            {
                Directory.Delete(result.StagingDirectory, recursive: true);
            }
        }
        catch (Exception ex)
        {
            _log.Warn("清理主题包临时目录失败：" + result.StagingDirectory, ex);
        }
    }

    private ThemePackImportResult ApplyCore(ThemePackImportResult inspected)
    {
        if (!inspected.Validation.IsValid || inspected.ThemeImport.Theme is null)
        {
            return With(
                inspected,
                themeImport: inspected.ThemeImport,
                message: "校验未通过，未写入。",
                themeImported: false,
                imported: false,
                iconCount: 0);
        }

        var appliedTheme = _themeImport.Apply(inspected.ThemeImport);
        if (!appliedTheme.Imported)
        {
            return With(
                inspected,
                themeImport: appliedTheme,
                message: "主题写入失败：" + appliedTheme.Message,
                themeImported: false,
                imported: false,
                iconCount: 0);
        }

        if (inspected.IconPackSourceDirectory is null || inspected.IconPackDirectory is null)
        {
            return With(
                inspected,
                themeImport: appliedTheme,
                message: "主题已导入；此包不含图标资源。",
                themeImported: true,
                imported: true,
                iconCount: 0);
        }

        try
        {
            var copied = CopyIconPack(inspected.IconPackSourceDirectory, inspected.IconPackDirectory);
            _log.Info($"主题包图标已安装：{inspected.SourceIconPackId} → {inspected.IconPackDirectory}（{copied} 个文件）");
            return With(
                inspected,
                themeImport: appliedTheme,
                message: $"已导入主题，并安装图标包 {inspected.IconPackId}（{copied} 个文件）。",
                themeImported: true,
                imported: true,
                iconCount: copied);
        }
        catch (Exception ex)
        {
            _log.Error("主题已导入，但图标包安装失败", ex);
            return With(
                inspected,
                themeImport: appliedTheme,
                message: "主题已导入，但图标包安装失败：" + ex.Message,
                themeImported: true,
                imported: false,
                iconCount: 0);
        }
    }

    private ThemePackImportResult InspectArchive(string archivePath)
    {
        var stagingDirectory = Path.Combine(
            Path.GetTempPath(),
            "MacLike",
            "pack-import",
            "zip-" + Guid.NewGuid().ToString("N"));

        var validation = new ValidationResult();
        try
        {
            _fileSystem.EnsureDirectory(stagingDirectory);
            if (!TryExtractArchive(archivePath, stagingDirectory, validation))
            {
                CleanupPath(stagingDirectory);
                return InvalidArchive(archivePath, stagingDirectory, validation);
            }

            var packDirectory = ResolvePackDirectory(stagingDirectory, validation);
            if (packDirectory is null)
            {
                CleanupPath(stagingDirectory);
                return InvalidArchive(archivePath, stagingDirectory, validation);
            }

            var result = InspectDirectory(packDirectory, archivePath, stagingDirectory);
            if (!result.Validation.IsValid)
            {
                CleanupPath(stagingDirectory);
            }

            return result;
        }
        catch (Exception ex)
        {
            _log.Warn("主题包 zip 解压失败", ex);
            CleanupPath(stagingDirectory);
            validation.Add("PACK_ZIP", Severity.Error, "$", "zip 解压失败：" + ex.Message);
            return InvalidArchive(archivePath, stagingDirectory, validation);
        }
    }

    private ThemePackImportResult InspectDirectory(
        string packDirectory,
        string sourcePackPath,
        string? stagingDirectory)
    {
        var validation = new ValidationResult();
        var themePath = Path.Combine(packDirectory, "theme.json");
        var themeImport = _themeImport.Inspect(themePath);
        foreach (var issue in themeImport.Validation.Issues)
        {
            validation.Add(issue);
        }

        var icon = InspectIconPack(packDirectory, validation);

        return new ThemePackImportResult
        {
            SourcePackPath = sourcePackPath,
            PackDirectory = packDirectory,
            ThemePath = themePath,
            ThemeImport = themeImport,
            Validation = validation,
            SourceIconPackId = icon?.SourceId,
            IconPackId = icon?.TargetId,
            IconPackDirectory = icon?.TargetDirectory,
            IconPackSourceDirectory = icon?.SourceDirectory,
            IconPackFileCount = icon?.Files.Count ?? 0,
            Message = validation.IsValid ? "校验通过，可导入" : "校验未通过",
            StagingDirectory = stagingDirectory,
        };
    }

    private string? ResolvePackDirectory(string stagingDirectory, ValidationResult validation)
    {
        if (_fileSystem.FileExists(Path.Combine(stagingDirectory, "theme.json")))
        {
            return stagingDirectory;
        }

        var directories = Directory.EnumerateDirectories(stagingDirectory).ToList();
        var rootFiles = Directory.EnumerateFiles(stagingDirectory).ToList();
        if (directories.Count == 1 &&
            rootFiles.Count == 0 &&
            _fileSystem.FileExists(Path.Combine(directories[0], "theme.json")))
        {
            return directories[0];
        }

        validation.Add(
            "PACK_ZIP_ROOT",
            Severity.Error,
            "$",
            "zip 根目录必须包含 theme.json，或只有一个包含 theme.json 的包根目录。");
        return null;
    }

    private bool TryExtractArchive(
        string archivePath,
        string stagingDirectory,
        ValidationResult validation)
    {
        long totalBytes = 0;
        var entryCount = 0;
        var extracted = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        using var archive = ZipFile.OpenRead(archivePath);
        foreach (var entry in archive.Entries)
        {
            entryCount++;
            if (entryCount > MaxArchiveEntries)
            {
                validation.Add(
                    "PACK_ZIP_LIMIT",
                    Severity.Error,
                    "$",
                    $"zip 条目超过限制（{MaxArchiveEntries} 个）。");
                return false;
            }

            if (string.IsNullOrWhiteSpace(entry.FullName))
            {
                continue;
            }

            var relative = entry.FullName.Replace('\\', '/');
            if (relative.StartsWith("/", StringComparison.Ordinal) ||
                relative.Contains(':') ||
                relative.IndexOf('\0') >= 0)
            {
                validation.Add("PACK_ZIP_ENTRY", Severity.Error, "$", "zip 包含非法路径：" + entry.FullName);
                return false;
            }

            var segments = relative.Split('/');
            if (segments.Any(segment => segment == ".."))
            {
                validation.Add("PACK_ZIP_ENTRY", Severity.Error, "$", "zip 包含上级目录路径：" + entry.FullName);
                return false;
            }

            if (!extracted.Add(relative.TrimEnd('/')))
            {
                validation.Add("PACK_ZIP_ENTRY", Severity.Error, "$", "zip 包含重复条目：" + entry.FullName);
                return false;
            }

            var destination = Path.GetFullPath(Path.Combine(stagingDirectory, relative));
            var root = Path.GetFullPath(stagingDirectory);
            var rootWithSeparator = root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                + Path.DirectorySeparatorChar;
            if (destination.Length <= root.Length ||
                !destination.StartsWith(rootWithSeparator, StringComparison.OrdinalIgnoreCase))
            {
                validation.Add("PACK_ZIP_ENTRY", Severity.Error, "$", "zip 条目越出解压目录：" + entry.FullName);
                return false;
            }

            if (string.IsNullOrEmpty(entry.Name))
            {
                Directory.CreateDirectory(destination);
                continue;
            }

            totalBytes += entry.Length;
            if (totalBytes > MaxArchiveUncompressedBytes)
            {
                validation.Add(
                    "PACK_ZIP_LIMIT",
                    Severity.Error,
                    "$",
                    $"zip 解压后超过 {MaxArchiveUncompressedBytes / 1024 / 1024} MB 限制。");
                return false;
            }

            var parent = Path.GetDirectoryName(destination);
            if (parent is not null)
            {
                Directory.CreateDirectory(parent);
            }

            using var input = entry.Open();
            using var output = new FileStream(destination, FileMode.Create, FileAccess.Write, FileShare.None);
            input.CopyTo(output);
        }

        return true;
    }

    private ThemePackImportResult InvalidArchive(
        string archivePath,
        string stagingDirectory,
        ValidationResult validation)
    {
        var themeImport = new ThemeImportResult
        {
            SourcePath = archivePath,
            Validation = validation,
            Message = "zip 主题包校验未通过",
        };

        return new ThemePackImportResult
        {
            SourcePackPath = archivePath,
            PackDirectory = archivePath,
            ThemePath = Path.Combine(stagingDirectory, "theme.json"),
            ThemeImport = themeImport,
            Validation = validation,
            Message = "zip 主题包校验未通过",
        };
    }

    private ThemePackImportResult InvalidPath(string sourcePath, string message)
    {
        var validation = new ValidationResult().Add("PACK_PATH", Severity.Error, "$", message);
        var themeImport = new ThemeImportResult
        {
            SourcePath = sourcePath,
            Validation = validation,
            Message = message,
        };

        return new ThemePackImportResult
        {
            SourcePackPath = sourcePath,
            PackDirectory = sourcePath,
            ThemePath = sourcePath,
            ThemeImport = themeImport,
            Validation = validation,
            Message = message,
        };
    }

    private IconAttachment? InspectIconPack(string packDirectory, ValidationResult validation)
    {
        var manifestPath = Path.Combine(packDirectory, "pack.json");
        if (!_fileSystem.FileExists(manifestPath))
        {
            return null;
        }

        PackManifest? manifest;
        try
        {
            manifest = JsonSerializer.Deserialize<PackManifest>(_fileSystem.ReadAllText(manifestPath), JsonOptions);
        }
        catch (Exception ex)
        {
            _log.Warn("主题包 pack.json 解析失败", ex);
            validation.Add("PACK_MANIFEST_JSON", Severity.Error, "$", "pack.json 解析失败：" + ex.Message);
            return null;
        }

        if (manifest?.IconPack is null)
        {
            return null;
        }

        var sourceId = (manifest.IconPack.Id ?? string.Empty).Trim();
        if (!IsSafeId(sourceId))
        {
            validation.Add("PACK_ICON_ID", Severity.Error, "iconPack.id", "图标包 id 为空或包含非法路径字符。");
            return null;
        }

        var sourceDirectory = Path.Combine(packDirectory, "icons", sourceId);
        if (!_fileSystem.DirectoryExists(sourceDirectory))
        {
            validation.Add("PACK_ICON_DIR", Severity.Error, "iconPack.directory", "找不到主题包内的图标目录：icons/" + sourceId);
            return null;
        }

        var iconManifestPath = Path.Combine(sourceDirectory, "manifest.json");
        if (!_fileSystem.FileExists(iconManifestPath))
        {
            validation.Add("PACK_ICON_MANIFEST", Severity.Error, "iconPack.directory", "图标目录缺少 manifest.json。");
            return null;
        }

        var files = _fileSystem.EnumerateFiles(sourceDirectory, "*", recursive: true);
        if (files.Count == 0)
        {
            validation.Add("PACK_ICON_EMPTY", Severity.Error, "iconPack.directory", "图标目录为空。");
            return null;
        }

        if (manifest.IconPack.FileCount > 0 && manifest.IconPack.FileCount != files.Count)
        {
            validation.Add(
                "PACK_ICON_COUNT",
                Severity.Warning,
                "iconPack.fileCount",
                $"pack.json 记录 {manifest.IconPack.FileCount} 个文件，实际 {files.Count} 个；按实际文件导入。");
        }

        var targetId = AllocateIconPackId(sourceId);
        var targetDirectory = Path.Combine(_paths.IconsDirectory, targetId);
        return new IconAttachment(sourceId, sourceDirectory, targetId, targetDirectory, files);
    }

    private string AllocateIconPackId(string sourceId)
    {
        var candidate = sourceId;
        var suffix = 2;
        while (_fileSystem.DirectoryExists(Path.Combine(_paths.IconsDirectory, candidate)))
        {
            candidate = sourceId + "-" + suffix;
            suffix++;
        }

        return candidate;
    }

    private int CopyIconPack(string sourceDirectory, string targetDirectory)
    {
        if (_fileSystem.DirectoryExists(targetDirectory))
        {
            throw new IOException("目标图标目录已存在：" + targetDirectory);
        }

        _fileSystem.EnsureDirectory(targetDirectory);
        var files = _fileSystem.EnumerateFiles(sourceDirectory, "*", recursive: true);
        var copied = 0;
        foreach (var file in files)
        {
            var relative = Path.GetRelativePath(sourceDirectory, file);
            if (string.IsNullOrWhiteSpace(relative) ||
                relative.StartsWith("..", StringComparison.Ordinal) ||
                Path.IsPathRooted(relative))
            {
                throw new InvalidOperationException("图标包包含非法路径：" + file);
            }

            var destination = Path.Combine(targetDirectory, relative);
            var parent = Path.GetDirectoryName(destination);
            if (parent is not null)
            {
                _fileSystem.EnsureDirectory(parent);
            }

            _fileSystem.WriteAllBytes(destination, _fileSystem.ReadAllBytes(file));
            copied++;
        }

        return copied;
    }

    private static void CleanupPath(string path)
    {
        try
        {
            if (Directory.Exists(path))
            {
                Directory.Delete(path, recursive: true);
            }
        }
        catch
        {
            // 清理失败不影响导入结果；服务层会在 Cleanup 中记录。
        }
    }

    private static bool IsSafeId(string id)
    {
        if (string.IsNullOrWhiteSpace(id) || id is "." or "..")
        {
            return false;
        }

        if (!string.Equals(id, Path.GetFileName(id), StringComparison.Ordinal))
        {
            return false;
        }

        return id.IndexOfAny(Path.GetInvalidFileNameChars()) < 0;
    }

    private static ThemePackImportResult With(
        ThemePackImportResult source,
        ThemeImportResult themeImport,
        string message,
        bool themeImported,
        bool imported,
        int iconCount)
    {
        return new ThemePackImportResult
        {
            SourcePackPath = source.SourcePackPath,
            PackDirectory = source.PackDirectory,
            ThemePath = source.ThemePath,
            ThemeImport = themeImport,
            Validation = source.Validation,
            SourceIconPackId = source.SourceIconPackId,
            IconPackId = source.IconPackId,
            IconPackDirectory = source.IconPackDirectory,
            IconPackSourceDirectory = source.IconPackSourceDirectory,
            IconPackFileCount = iconCount,
            ThemeImported = themeImported,
            Imported = imported,
            Message = message,
            StagingDirectory = source.StagingDirectory,
        };
    }

    private sealed class IconAttachment
    {
        public IconAttachment(
            string sourceId,
            string sourceDirectory,
            string targetId,
            string targetDirectory,
            IReadOnlyList<string> files)
        {
            SourceId = sourceId;
            SourceDirectory = sourceDirectory;
            TargetId = targetId;
            TargetDirectory = targetDirectory;
            Files = files;
        }

        public string SourceId { get; }

        public string SourceDirectory { get; }

        public string TargetId { get; }

        public string TargetDirectory { get; }

        public IReadOnlyList<string> Files { get; }
    }

    private sealed class PackManifest
    {
        public PackIconPack? IconPack { get; set; }
    }

    private sealed class PackIconPack
    {
        public string? Id { get; set; }

        public string? Directory { get; set; }

        public int FileCount { get; set; }
    }
}
