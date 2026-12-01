using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using MacLike.Core.Application.Abstractions;
using MacLike.Core.Domain.Theme;

namespace MacLike.Core.Application.Adapters;

/// <summary>
/// 针对已知 JSON 配置文件的受控适配器：只修改声明的键，保留未知键；
/// 写入前备份，写入后回读校验；组件运行、文件缺失或 JSON 无效时一律拒绝写入。
/// </summary>
public abstract class JsonThemeConfigAdapter : IComponentConfigAdapter
{
    private static readonly JsonSerializerOptions WriteOptions = new()
    {
        WriteIndented = true,
    };

    private readonly IFileSystem _files;
    private readonly ILogService _log;
    private readonly string _backupDirectory;

    protected JsonThemeConfigAdapter(
        IFileSystem files,
        ILogService log,
        string componentId,
        string componentName,
        string filePath,
        string backupDirectory,
        string description)
    {
        _files = files ?? throw new ArgumentNullException(nameof(files));
        _log = log ?? throw new ArgumentNullException(nameof(log));
        ComponentId = componentId;
        ComponentName = componentName;
        FilePath = filePath;
        _backupDirectory = backupDirectory;
        Description = description;
    }

    public string ComponentId { get; }

    public string ComponentName { get; }

    public string FilePath { get; }

    public string Description { get; }

    public string BackupDirectory => _backupDirectory;

    protected abstract IReadOnlyList<AdapterSetting> BuildSettings(ThemeDocument theme, JsonObject root);

    protected virtual string DescribeValue(string key, JsonNode? value)
        => value switch
        {
            null => "(默认)",
            JsonValue v when v.TryGetValue<bool>(out var b) => b ? "开" : "关",
            JsonValue v when v.TryGetValue<string>(out var s) => s,
            _ => value.ToJsonString(),
        };

    public IReadOnlyList<string> ListBackups()
    {
        if (!_files.DirectoryExists(_backupDirectory))
        {
            return Array.Empty<string>();
        }

        return _files.EnumerateFiles(_backupDirectory, "*", recursive: false)
            .Where(IsBackupPath)
            .Where(p =>
            {
                var name = Path.GetFileName(p);
                return name.Contains(".bak-", StringComparison.OrdinalIgnoreCase)
                    || name.Contains(".before-restore-", StringComparison.OrdinalIgnoreCase);
            })
            .OrderByDescending(p => Path.GetFileName(p), StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public ComponentConfigApplyResult Restore(string backupPath, bool running)
    {
        if (running)
        {
            return Failed("跳过：组件正在运行，先退出再恢复配置。");
        }

        if (string.IsNullOrWhiteSpace(backupPath) || !IsBackupPath(backupPath))
        {
            return Failed("失败：只允许恢复适配器备份目录内的文件。");
        }

        if (!_files.FileExists(backupPath))
        {
            return Failed("失败：找不到备份文件。");
        }

        try
        {
            var content = _files.ReadAllText(backupPath);
            _ = ParseObject(content);
            string? beforeRestore = null;
            if (_files.FileExists(FilePath))
            {
                beforeRestore = BuildBackupPath("before-restore");
                _files.WriteAllText(beforeRestore, _files.ReadAllText(FilePath));
            }

            _files.WriteAllText(FilePath, content);
            _ = ReadRoot();
            _log.Info($"{ComponentName} 配置已从备份恢复：{backupPath}；恢复前状态：{beforeRestore ?? "(无原文件)"}");
            return new ComponentConfigApplyResult
            {
                ComponentId = ComponentId,
                ComponentName = ComponentName,
                FilePath = FilePath,
                Applied = true,
                Message = beforeRestore is null
                    ? "已恢复备份；原文件不存在，未另存恢复前状态。"
                    : $"已恢复备份；恢复前状态已另存：{Path.GetFileName(beforeRestore)}",
                BackupPath = beforeRestore,
            };
        }
        catch (Exception ex)
        {
            _log.Error($"{ComponentName} 配置恢复失败", ex);
            return Failed("失败：" + ex.Message);
        }
    }

    public ComponentConfigPreview Preview(ThemeDocument theme, bool installed, bool running)
    {
        var state = ComponentConfigState.Ready;
        var status = "可同步";
        var exists = _files.FileExists(FilePath);
        var changes = new List<ComponentConfigChange>();

        if (!installed)
        {
            state = ComponentConfigState.NotInstalled;
            status = "未安装";
        }
        else if (!exists)
        {
            state = ComponentConfigState.FileMissing;
            status = "配置文件未生成，先启动一次组件";
        }
        else
        {
            try
            {
                var root = ReadRoot();
                var settings = BuildSettings(theme, root);
                changes = BuildChanges(root, settings);
                if (running)
                {
                    state = ComponentConfigState.ComponentRunning;
                    status = "组件正在运行，先退出再同步";
                }
            }
            catch (JsonException ex)
            {
                state = ComponentConfigState.InvalidJson;
                status = "配置文件不是有效 JSON：" + ex.Message;
            }
            catch (Exception ex) when (ex is IOException or InvalidOperationException)
            {
                state = ComponentConfigState.InvalidJson;
                status = "读取配置失败：" + ex.Message;
            }
        }

        return new ComponentConfigPreview
        {
            ComponentId = ComponentId,
            ComponentName = ComponentName,
            FilePath = FilePath,
            Installed = installed,
            ComponentRunning = running,
            FileExists = exists,
            Writable = true,
            State = state,
            StatusText = status,
            Changes = changes,
        };
    }

    public ComponentConfigApplyResult Apply(ThemeDocument theme, bool installed, bool running)
    {
        var preview = Preview(theme, installed, running);
        if (!preview.CanApply)
        {
            return new ComponentConfigApplyResult
            {
                ComponentId = ComponentId,
                ComponentName = ComponentName,
                FilePath = FilePath,
                Applied = false,
                Message = "跳过：" + preview.StatusText,
            };
        }

        try
        {
            var original = _files.ReadAllText(FilePath);
            var root = ParseObject(original);
            var settings = BuildSettings(theme, root);
            var changes = BuildChanges(root, settings).Where(c => c.Changed).ToList();
            if (changes.Count == 0)
            {
                return new ComponentConfigApplyResult
                {
                    ComponentId = ComponentId,
                    ComponentName = ComponentName,
                    FilePath = FilePath,
                    Applied = false,
                    Message = "配置已与主题一致，未写入。",
                };
            }

            var backupPath = BuildBackupPath();
            _files.EnsureDirectory(Path.GetDirectoryName(backupPath) ?? _backupDirectory);
            _files.WriteAllText(backupPath, original);
            _log.Info($"{ComponentName} 配置备份：{backupPath}");

            foreach (var setting in settings.Where(s => s.Changed))
            {
                root[setting.Key] = setting.Proposed?.DeepClone();
            }

            var next = root.ToJsonString(WriteOptions);
            _files.WriteAllText(FilePath, next);

            var verify = Preview(theme, installed, running: false);
            if (verify.State != ComponentConfigState.Ready || verify.ChangedCount != 0)
            {
                throw new InvalidOperationException($"{ComponentName} 写入后校验失败：{verify.StatusText}");
            }

            _log.Info($"{ComponentName} 配置已写入：{string.Join(", ", changes.Select(c => c.Key))}");
            return new ComponentConfigApplyResult
            {
                ComponentId = ComponentId,
                ComponentName = ComponentName,
                FilePath = FilePath,
                Applied = true,
                Message = $"已写入 {changes.Count} 项，备份：{Path.GetFileName(backupPath)}",
                BackupPath = backupPath,
                ChangedCount = changes.Count,
            };
        }
        catch (Exception ex)
        {
            _log.Error($"{ComponentName} 配置写入失败", ex);
            return new ComponentConfigApplyResult
            {
                ComponentId = ComponentId,
                ComponentName = ComponentName,
                FilePath = FilePath,
                Applied = false,
                Message = "失败：" + ex.Message,
            };
        }
    }

    private JsonObject ReadRoot()
    {
        var text = _files.ReadAllText(FilePath);
        return ParseObject(text);
    }

    private static JsonObject ParseObject(string text)
    {
        var node = JsonNode.Parse(text);
        return node as JsonObject
            ?? throw new JsonException("配置根节点不是 JSON 对象。");
    }

    private List<ComponentConfigChange> BuildChanges(JsonObject root, IReadOnlyList<AdapterSetting> settings)
    {
        var changes = new List<ComponentConfigChange>();
        foreach (var setting in settings)
        {
            root.TryGetPropertyValue(setting.Key, out var current);
            var changed = !JsonNode.DeepEquals(current, setting.Proposed);
            setting.Changed = changed;
            changes.Add(new ComponentConfigChange(
                setting.Key,
                setting.Label,
                DescribeValue(setting.Key, current),
                DescribeValue(setting.Key, setting.Proposed),
                changed,
                setting.Note));
        }

        return changes;
    }

    private string BuildBackupPath(string marker = "bak")
    {
        var filename = Path.GetFileName(FilePath);
        var stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss-fff");
        return Path.Combine(_backupDirectory, $"{filename}.{marker}-{stamp}");
    }

    private bool IsBackupPath(string path)
    {
        try
        {
            var full = Path.GetFullPath(path);
            var root = Path.GetFullPath(_backupDirectory).TrimEnd(Path.DirectorySeparatorChar)
                + Path.DirectorySeparatorChar;
            return full.StartsWith(root, StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }

    private ComponentConfigApplyResult Failed(string message) => new()
    {
        ComponentId = ComponentId,
        ComponentName = ComponentName,
        FilePath = FilePath,
        Applied = false,
        Message = message,
    };

    protected sealed record AdapterSetting(
        string Key,
        string Label,
        JsonNode? Proposed,
        string Note)
    {
        public bool Changed { get; set; }
    }
}
