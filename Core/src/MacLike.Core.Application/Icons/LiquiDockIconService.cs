using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MacLike.Core.Application.Abstractions;

namespace MacLike.Core.Application.Icons;

/// <summary>
/// 按 LiquiDock 公开的 items.txt 契约写入逐项图标：
/// 只改普通 [item] 块的 icon 字段，保留注释、空行、未知键和其他块；
/// 写前备份，写后回读确认。不碰 system、separator、settings、plugin 块，
/// 也不碰带 icon-credit 的第三方来源项。
/// 契约来源：LiquiDock v0.3.0 README 的 Items 章节与 ItemStore.cpp。
/// </summary>
public sealed class LiquiDockIconService
{
    private readonly IFileSystem _files;
    private readonly ILogService _log;

    public LiquiDockIconService(
        IFileSystem files,
        ILogService log,
        string itemsPath,
        string backupDirectory)
    {
        _files = files ?? throw new ArgumentNullException(nameof(files));
        _log = log ?? throw new ArgumentNullException(nameof(log));
        ItemsPath = itemsPath ?? throw new ArgumentNullException(nameof(itemsPath));
        BackupDirectory = backupDirectory ?? throw new ArgumentNullException(nameof(backupDirectory));
    }

    public string ItemsPath { get; }

    public string BackupDirectory { get; }

    public DockIconPreview Preview(DockIconPack pack)
    {
        if (string.IsNullOrWhiteSpace(pack.Id) || string.IsNullOrWhiteSpace(pack.IconPath))
        {
            return EmptyPreview("图标包信息不完整。");
        }

        if (!_files.FileExists(ItemsPath))
        {
            return EmptyPreview("找不到 LiquiDock 的 items.txt；先运行一次 LiquiDock 并往 Dock 添加应用。");
        }

        if (!_files.FileExists(pack.IconPath))
        {
            return EmptyPreview("图标文件不存在：" + pack.IconPath);
        }

        try
        {
            var analysis = Analyze(_files.ReadAllText(ItemsPath), pack);
            if (analysis.Matches.Count == 0)
            {
                return new DockIconPreview
                {
                    ItemsPath = ItemsPath,
                    FileExists = true,
                    Matches = Array.Empty<DockIconMatch>(),
                    StatusText = "没有匹配的 Dock 项。图标包 id/名称需与 Dock 标签或程序文件名一致（忽略大小写、空格和连字符）。",
                };
            }

            return new DockIconPreview
            {
                ItemsPath = ItemsPath,
                FileExists = true,
                Matches = analysis.Matches,
                StatusText = $"将更新 {analysis.Matches.Count} 个 Dock 项的 icon 字段；只写公开 items.txt。",
            };
        }
        catch (Exception ex)
        {
            _log.Warn("读取 LiquiDock items.txt 失败：" + ItemsPath, ex);
            return EmptyPreview("读取 items.txt 失败：" + ex.Message);
        }
    }

    public DockIconApplyResult Apply(DockIconPack pack)
    {
        var preview = Preview(pack);
        if (!preview.CanApply)
        {
            return Failed(preview.StatusText);
        }

        try
        {
            var original = _files.ReadAllText(ItemsPath);
            var analysis = Analyze(original, pack);
            if (analysis.Matches.Count == 0)
            {
                return Failed("没有匹配的 Dock 项，未写入。");
            }

            var backupPath = AllocateBackupPath();
            _files.EnsureDirectory(BackupDirectory);
            _files.WriteAllText(backupPath, original);

            _files.WriteAllText(ItemsPath, analysis.Content);

            var verified = Analyze(_files.ReadAllText(ItemsPath), pack);
            if (verified.Matches.Count < analysis.Matches.Count ||
                verified.Matches.Any(m => !string.Equals(m.CurrentIcon, pack.IconPath, StringComparison.OrdinalIgnoreCase)))
            {
                _files.WriteAllText(ItemsPath, original);
                _log.Error("LiquiDock 图标写入回读校验失败，已恢复原文件。");
                return Failed("写入后回读校验失败，已恢复原文件。请检查 items.txt 是否被 LiquiDock 同时改写。");
            }

            _log.Info($"LiquiDock 图标已写入：{analysis.Matches.Count} 项，备份 {backupPath}");
            return new DockIconApplyResult
            {
                Applied = true,
                ItemsPath = ItemsPath,
                Message = $"已更新 {analysis.Matches.Count} 个 Dock 项的 icon 字段。LiquiDock 正在运行时，重启后生效。",
                BackupPath = backupPath,
                ChangedCount = analysis.Matches.Count,
            };
        }
        catch (Exception ex)
        {
            _log.Error("写入 LiquiDock items.txt 失败", ex);
            return Failed("写入失败：" + ex.Message);
        }
    }

    private DockIconPreview EmptyPreview(string status)
        => new()
        {
            ItemsPath = ItemsPath,
            FileExists = _files.FileExists(ItemsPath),
            Matches = Array.Empty<DockIconMatch>(),
            StatusText = status,
        };

    private DockIconApplyResult Failed(string message)
        => new()
        {
            Applied = false,
            ItemsPath = ItemsPath,
            Message = message,
        };

    private string AllocateBackupPath()
    {
        var stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss-fff");
        var candidate = Path.Combine(BackupDirectory, "items.bak-" + stamp);
        if (!_files.FileExists(candidate))
        {
            return candidate;
        }

        for (var i = 2; i < 1000; i++)
        {
            candidate = Path.Combine(BackupDirectory, $"items.bak-{stamp}-{i}");
            if (!_files.FileExists(candidate))
            {
                return candidate;
            }
        }

        throw new InvalidOperationException("备份文件过多，无法创建新备份。");
    }

    private static Analysis Analyze(string content, DockIconPack pack)
    {
        var newline = content.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
        var lines = content.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n').ToList();
        var blocks = ParseBlocks(lines);
        var targets = new[] { pack.Id, pack.Name }
            .Where(t => !string.IsNullOrWhiteSpace(t))
            .Select(Normalize)
            .Where(t => t.Length > 0)
            .Distinct(StringComparer.Ordinal)
            .ToList();

        var matches = new List<DockIconMatch>();
        foreach (var block in blocks)
        {
            if (!block.IsPlainApp || block.Path.Length == 0)
            {
                continue;
            }

            var label = string.IsNullOrWhiteSpace(block.Label) ? Stem(block.Path) : block.Label;
            var labelKey = Normalize(label);
            var pathKey = Normalize(Stem(block.Path));
            var reason = targets.Contains(labelKey)
                ? "标签匹配"
                : targets.Contains(pathKey)
                    ? "程序名匹配"
                    : null;
            if (reason is null)
            {
                continue;
            }

            matches.Add(new DockIconMatch
            {
                Label = label,
                Path = block.Path,
                CurrentIcon = block.Icon,
                MatchReason = reason,
                LineNumber = block.HeaderLine + 1,
            });
        }

        // 从后往前改，插入行不会让前面块的索引失效。
        for (var i = blocks.Count - 1; i >= 0; i--)
        {
            var block = blocks[i];
            var match = matches.FirstOrDefault(m => m.LineNumber == block.HeaderLine + 1);
            if (match is null)
            {
                continue;
            }

            if (block.IconLine >= 0)
            {
                lines[block.IconLine] = IndentOf(lines[block.IconLine]) + "icon    = " + pack.IconPath;
            }
            else
            {
                var anchor = block.LabelLine >= 0
                    ? block.LabelLine
                    : block.PathLine >= 0
                        ? block.PathLine
                        : block.HeaderLine;
                lines.Insert(anchor + 1, IndentOf(lines[anchor]) + "icon    = " + pack.IconPath);
            }
        }

        return new Analysis
        {
            Matches = matches,
            Content = string.Join(newline, lines),
        };
    }

    private static IReadOnlyList<Block> ParseBlocks(IReadOnlyList<string> lines)
    {
        var blocks = new List<Block>();
        Block? current = null;
        for (var i = 0; i < lines.Count; i++)
        {
            var trimmed = lines[i].Trim();
            if (string.Equals(trimmed, "[item]", StringComparison.OrdinalIgnoreCase))
            {
                current = new Block { HeaderLine = i };
                blocks.Add(current);
                continue;
            }

            if (trimmed.StartsWith("[", StringComparison.Ordinal) && trimmed.EndsWith("]", StringComparison.Ordinal))
            {
                current = null;
                continue;
            }

            if (current is null)
            {
                continue;
            }

            var equals = trimmed.IndexOf('=');
            if (equals < 0)
            {
                continue;
            }

            var key = trimmed[..equals].Trim();
            var value = trimmed[(equals + 1)..].Trim();
            switch (key)
            {
                case "kind":
                    current.Kind = value;
                    break;
                case "system":
                    current.System = value;
                    break;
                case "path":
                    current.Path = value;
                    current.PathLine = i;
                    break;
                case "label":
                    current.Label = value;
                    current.LabelLine = i;
                    break;
                case "icon":
                    current.Icon = value;
                    current.IconLine = i;
                    break;
                case "icon-credit":
                    current.IconCredit = value;
                    break;
            }
        }

        return blocks;
    }

    private static string Stem(string path)
    {
        var name = Path.GetFileName(path.Trim());
        return Path.GetFileNameWithoutExtension(name);
    }

    private static string Normalize(string value)
        => new(value.Where(char.IsLetterOrDigit)
            .Select(char.ToLowerInvariant)
            .ToArray());

    private static string IndentOf(string line)
        => line[..(line.Length - line.TrimStart().Length)];

    private sealed class Block
    {
        public int HeaderLine { get; init; }

        public string Kind { get; set; } = string.Empty;

        public string System { get; set; } = string.Empty;

        public string Path { get; set; } = string.Empty;

        public string Label { get; set; } = string.Empty;

        public string Icon { get; set; } = string.Empty;

        public string IconCredit { get; set; } = string.Empty;

        public int PathLine { get; set; } = -1;

        public int LabelLine { get; set; } = -1;

        public int IconLine { get; set; } = -1;

        public bool IsPlainApp
            => string.IsNullOrWhiteSpace(System)
               && string.IsNullOrWhiteSpace(IconCredit)
               && !string.Equals(Kind, "separator", StringComparison.OrdinalIgnoreCase)
               && !string.Equals(Kind, "settings", StringComparison.OrdinalIgnoreCase)
               && !string.Equals(Kind, "plugin", StringComparison.OrdinalIgnoreCase);
    }

    private sealed class Analysis
    {
        public required IReadOnlyList<DockIconMatch> Matches { get; init; }

        public required string Content { get; init; }
    }
}
