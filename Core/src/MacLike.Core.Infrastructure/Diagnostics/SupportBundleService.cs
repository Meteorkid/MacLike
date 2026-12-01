using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.Json;
using MacLike.Core.Application.Abstractions;
using MacLike.Core.Application.Adapters;
using MacLike.Core.Application.Diagnostics;
using MacLike.Core.Application.Paths;
using MacLike.Core.Domain.Components;
using MacLike.Core.Domain.Snapshot;

namespace MacLike.Core.Infrastructure.Diagnostics;

public sealed class SupportBundleResult
{
    public required string FilePath { get; init; }

    public long SizeBytes { get; init; }

    public int EntryCount { get; init; }
}

/// <summary>
/// 支持包：把排障需要的主题、设置、体检、冲突、组件状态和最近日志打成一个 zip。
/// 只读现有数据，不改配置、不安装组件、不启动进程。
/// </summary>
public sealed class SupportBundleService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private const int MaxLogBytes = 512 * 1024;

    private readonly AppPaths _paths;
    private readonly ILogService _log;

    public SupportBundleService(AppPaths paths, ILogService log)
    {
        _paths = paths ?? throw new ArgumentNullException(nameof(paths));
        _log = log ?? throw new ArgumentNullException(nameof(log));
    }

    public SupportBundleResult Create(SupportBundleData data, string? outputRoot = null)
    {
        ArgumentNullException.ThrowIfNull(data);

        var root = string.IsNullOrWhiteSpace(outputRoot) ? _paths.ExportsDirectory : outputRoot!;
        Directory.CreateDirectory(root);

        var stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture);
        var path = Path.Combine(root, $"maclike-support-{stamp}.zip");
        var temp = path + ".tmp";
        var entries = 0;

        try
        {
            using (var stream = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
            using (var archive = new ZipArchive(stream, ZipArchiveMode.Create))
            {
                entries += WriteText(archive, "README.txt", BuildReadme());
                entries += WriteText(archive, "summary.txt", BuildSummary(data));
                entries += WriteJson(archive, "system.json", data.System);
                entries += WriteJson(archive, "theme.json", data.Theme);
                entries += WriteJson(archive, "settings.json", data.Settings);
                entries += WriteJson(archive, "health.json", data.Health);
                entries += WriteJson(archive, "conflicts.json", data.Conflicts);
                entries += WriteJson(archive, "components.json", data.Components.Select(ToComponentDto).ToArray());
                entries += WriteJson(archive, "adapters.json", data.Adapters.Select(ToAdapterDto).ToArray());
                entries += WriteJson(archive, "snapshots.json", data.Snapshots.Select(ToSnapshotDto).ToArray());

                entries += WritePackageManifest(archive, data.PackageRoot);
                entries += WriteLogs(archive);
            }

            File.Move(temp, path, overwrite: true);
            var size = new FileInfo(path).Length;
            _log.Info($"诊断包已导出：{path}（{entries} 个条目，{size} bytes）");
            return new SupportBundleResult { FilePath = path, SizeBytes = size, EntryCount = entries };
        }
        catch
        {
            TryDelete(temp);
            throw;
        }
    }

    private int WriteJson(ZipArchive archive, string name, object payload)
    {
        return WriteText(archive, name, JsonSerializer.Serialize(payload, JsonOptions));
    }

    private int WriteText(ZipArchive archive, string name, string content)
    {
        var entry = archive.CreateEntry(name, CompressionLevel.Optimal);
        using var writer = new StreamWriter(entry.Open(), new UTF8Encoding(false));
        writer.Write(content);
        return 1;
    }

    private int WritePackageManifest(ZipArchive archive, string? packageRoot)
    {
        if (string.IsNullOrWhiteSpace(packageRoot))
        {
            return 0;
        }

        var manifestPath = Path.Combine(packageRoot, "manifest.json");
        if (!File.Exists(manifestPath))
        {
            return 0;
        }

        try
        {
            return WriteText(archive, "manifest.json", File.ReadAllText(manifestPath, Encoding.UTF8));
        }
        catch (Exception ex)
        {
            _log.Warn("诊断包读取 manifest 失败", ex);
            return 0;
        }
    }

    private int WriteLogs(ZipArchive archive)
    {
        var dir = _paths.LogsDirectory;
        if (!Directory.Exists(dir))
        {
            return 0;
        }

        var files = Directory.EnumerateFiles(dir, "*.log")
            .Select(p => new FileInfo(p))
            .OrderByDescending(f => f.LastWriteTimeUtc)
            .Take(5)
            .ToList();

        var count = 0;
        foreach (var file in files)
        {
            try
            {
                count += WriteText(archive, "logs/" + file.Name, ReadTail(file.FullName, MaxLogBytes));
            }
            catch (Exception ex)
            {
                _log.Warn($"诊断包读取日志失败：{file.Name}", ex);
            }
        }

        return count;
    }

    private static string ReadTail(string path, int maxBytes)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        var truncated = stream.Length > maxBytes;
        var length = (int)Math.Min(stream.Length, maxBytes);
        if (truncated)
        {
            stream.Seek(-length, SeekOrigin.End);
        }

        using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        var text = reader.ReadToEnd();
        return truncated
            ? $"…（仅保留末尾 {maxBytes / 1024} KB）\n\n{text}"
            : text;
    }

    private static object ToComponentDto(ComponentState state) => new
    {
        id = state.Id,
        name = state.Name,
        group = state.Group.ToString(),
        installed = state.Installed,
        running = state.Running,
        startupEnabled = state.StartupEnabled,
        resolvedPath = state.ResolvedPath,
        note = state.Note,
    };

    private static object ToSnapshotDto(SnapshotDocument snapshot) => new
    {
        name = snapshot.Name,
        fileName = snapshot.FileName,
        capturedAtUtc = snapshot.CapturedAtUtc,
        startupCount = snapshot.StartupEntries.Count,
        componentCount = snapshot.Components.Count,
        themeName = snapshot.Theme.Name,
    };

    private static object ToAdapterDto(ComponentConfigPreview preview) => new
    {
        id = preview.ComponentId,
        name = preview.ComponentName,
        path = preview.FilePath,
        installed = preview.Installed,
        running = preview.ComponentRunning,
        state = preview.State.ToString(),
        status = preview.StatusText,
        changedCount = preview.ChangedCount,
        changes = preview.Changes.Select(c => new
        {
            key = c.Key,
            label = c.Label,
            current = c.CurrentValue,
            proposed = c.ProposedValue,
            changed = c.Changed,
        }).ToArray(),
    };

    private static string BuildSummary(SupportBundleData data)
    {
        var sb = new StringBuilder();
        sb.AppendLine("MacLike Core 支持包");
        sb.AppendLine("生成时间：" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture));
        sb.AppendLine("版本：" + (string.IsNullOrWhiteSpace(data.Version) ? "unknown" : data.Version));
        sb.AppendLine();
        sb.AppendLine("系统：" + data.System.Caption + " " + data.System.Version + " build " + data.System.BuildNumber);
        sb.AppendLine("架构：" + data.System.Architecture + "　.NET：" + data.System.DotNetVersion);
        sb.AppendLine("机器：" + data.System.MachineName + "　用户：" + data.System.UserName);
        sb.AppendLine();
        sb.AppendLine("主题：" + data.Theme.Name + "　Dock：" + data.Theme.Targets.DockProvider);
        sb.AppendLine("体检：" + data.Health.Score + "/100（" + data.Health.Grade + "）· " + data.Health.Summary);
        sb.AppendLine("组件：" + data.Health.InstalledCount + "/" + data.Health.ComponentCount + " 已装，"
            + data.Health.RunningCount + " 个在运行");
        sb.AppendLine("配置适配器：" + (data.Adapters.Count == 0
            ? "无"
            : string.Join("、", data.Adapters.Select(a => $"{a.ComponentName}（{a.StatusText}）"))));
        sb.AppendLine("冲突：" + data.Conflicts.Findings.Count + " 条");
        sb.AppendLine("快照：记录 " + data.Snapshots.Count + " 份（仅元信息，不含内容）");
        sb.AppendLine();
        sb.AppendLine("数据目录：" + data.DataRoot);
        sb.AppendLine("包根：" + (data.PackageRoot ?? "(未找到 manifest.json)"));
        return sb.ToString();
    }

    private static string BuildReadme()
    {
        return string.Join(Environment.NewLine, new[]
        {
            "MacLike Core 诊断包",
            string.Empty,
            "包含：system.json、theme.json、settings.json、health.json、conflicts.json、",
            "components.json、adapters.json（只含适配器状态与字段差异，不含配置原文）、snapshots.json（仅元信息）、manifest.json、最近 5 个日志文件。",
            string.Empty,
            "不包含：第三方组件私有配置原文、完整快照内容、可执行文件。",
            string.Empty,
            "隐私提醒：摘要和系统信息含机器名、用户名、本地路径。发给别人前请先检查内容。",
        });
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch
        {
            // 临时文件清理失败不影响主流程。
        }
    }
}
