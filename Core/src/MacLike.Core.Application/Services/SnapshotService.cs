using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MacLike.Core.Application.Abstractions;
using MacLike.Core.Domain.Components;
using MacLike.Core.Domain.Snapshot;
using MacLike.Core.Domain.Theme;

namespace MacLike.Core.Application.Services;

public sealed class RestoreResult
{
    public bool ThemeRestored { get; init; }

    public int StartupAdded { get; init; }

    public int StartupRemoved { get; init; }

    public IReadOnlyList<string> Messages { get; init; } = Array.Empty<string>();
}

/// <summary>
/// 快照服务：生效前记录、出问题回滚。
/// 只回滚 MacLike 自己管理的启动项和主题，不动用户其它启动项。
/// </summary>
public sealed class SnapshotService
{
    private readonly ISnapshotStore _store;
    private readonly IStartupService _startup;
    private readonly IThemeStore _themeStore;
    private readonly ILogService _log;

    public SnapshotService(
        ISnapshotStore store,
        IStartupService startup,
        IThemeStore themeStore,
        ILogService log)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _startup = startup ?? throw new ArgumentNullException(nameof(startup));
        _themeStore = themeStore ?? throw new ArgumentNullException(nameof(themeStore));
        _log = log ?? throw new ArgumentNullException(nameof(log));
    }

    public SnapshotDocument Capture(string name, ThemeDocument theme, IReadOnlyList<ComponentState> components)
    {
        ArgumentNullException.ThrowIfNull(theme);
        ArgumentNullException.ThrowIfNull(components);

        var snapshot = new SnapshotDocument
        {
            Name = string.IsNullOrWhiteSpace(name) ? "before-apply" : name,
            Theme = theme.Clone(),
            StartupEntries = _startup.List()
                .Select(e => new SnapshotStartupEntry(e.Label, e.TargetPath))
                .ToList(),
            Components = components
                .Select(c => new SnapshotComponentState(c.Id, c.Installed, c.StartupEnabled))
                .ToList(),
        };

        var file = _store.Save(snapshot);
        snapshot.FileName = Path.GetFileName(file);
        _log.Info($"已创建快照：{file}（启动项 {snapshot.StartupEntries.Count} 个，组件 {snapshot.Components.Count} 个）");
        return snapshot;
    }

    public RestoreResult Restore(SnapshotDocument snapshot, IReadOnlyList<ComponentState> currentComponents)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(currentComponents);

        var messages = new List<string>();
        var themeRestored = false;

        try
        {
            _themeStore.Save(snapshot.Theme);
            themeRestored = true;
            messages.Add("主题已回滚到快照版本。");
        }
        catch (Exception ex)
        {
            _log.Error("回滚主题失败", ex);
            messages.Add("主题回滚失败：" + ex.Message);
        }

        var added = 0;
        var removed = 0;

        foreach (var state in currentComponents.Where(c => c.Descriptor.Startup))
        {
            var saved = snapshot.Components.FirstOrDefault(c => c.Id == state.Id);
            var shouldEnable = saved?.StartupEnabled == true;

            try
            {
                if (shouldEnable && state.Installed && !string.IsNullOrWhiteSpace(state.ResolvedPath))
                {
                    if (_startup.Add(state.Name, state.ResolvedPath, Path.GetDirectoryName(state.ResolvedPath)))
                    {
                        added++;
                    }
                }
                else if (!shouldEnable)
                {
                    if (_startup.Remove(state.Name))
                    {
                        removed++;
                    }
                }
            }
            catch (Exception ex)
            {
                _log.Warn($"回滚 {state.Name} 启动项失败", ex);
            }
        }

        messages.Add($"启动项：恢复 {added} 个，移除 {removed} 个。");
        _log.Info($"快照回滚完成：{string.Join(" ", messages)}");

        return new RestoreResult
        {
            ThemeRestored = themeRestored,
            StartupAdded = added,
            StartupRemoved = removed,
            Messages = messages,
        };
    }
}
