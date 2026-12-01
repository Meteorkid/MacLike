using System;
using System.Collections.Generic;
using System.Linq;
using MacLike.Core.Domain.Theme;

namespace MacLike.Core.Application.Adapters;

public enum ComponentConfigState
{
    Ready = 0,
    NotInstalled,
    FileMissing,
    ComponentRunning,
    InvalidJson,
    Unsupported,
}

public sealed record ComponentConfigChange(
    string Key,
    string Label,
    string CurrentValue,
    string ProposedValue,
    bool Changed,
    string Note);

/// <summary>一个组件配置的只读预览；不打开、不停止、不修改组件。</summary>
public sealed class ComponentConfigPreview
{
    public required string ComponentId { get; init; }

    public required string ComponentName { get; init; }

    public required string FilePath { get; init; }

    public required bool Installed { get; init; }

    public required bool ComponentRunning { get; init; }

    public required bool FileExists { get; init; }

    public required bool Writable { get; init; }

    public required ComponentConfigState State { get; init; }

    public required string StatusText { get; init; }

    public required IReadOnlyList<ComponentConfigChange> Changes { get; init; }

    public int ChangedCount => Changes.Count(c => c.Changed);

    public bool CanApply => Installed
        && Writable
        && FileExists
        && !ComponentRunning
        && State == ComponentConfigState.Ready
        && ChangedCount > 0;
}

public sealed class ComponentConfigApplyResult
{
    public required string ComponentId { get; init; }

    public required string ComponentName { get; init; }

    public required string FilePath { get; init; }

    public required bool Applied { get; init; }

    public required string Message { get; init; }

    public string? BackupPath { get; init; }

    public int ChangedCount { get; init; }

    public bool Failed => !Applied && Message.StartsWith("失败", StringComparison.Ordinal);
}

public sealed class ComponentConfigAdapterInfo
{
    public required string ComponentId { get; init; }

    public required string ComponentName { get; init; }

    public required string FilePath { get; init; }

    public required string Description { get; init; }
}

public interface IComponentConfigAdapter
{
    string ComponentId { get; }

    string ComponentName { get; }

    string FilePath { get; }

    string Description { get; }

    string BackupDirectory { get; }

    IReadOnlyList<string> ListBackups();

    ComponentConfigPreview Preview(ThemeDocument theme, bool installed, bool running);

    ComponentConfigApplyResult Apply(ThemeDocument theme, bool installed, bool running);

    ComponentConfigApplyResult Restore(string backupPath, bool running);
}

/// <summary>适配器集合：只选已安装且有可写配置的组件，不猜不支持的组件。</summary>
public sealed class ComponentConfigAdapterService
{
    private readonly IReadOnlyList<IComponentConfigAdapter> _adapters;

    public ComponentConfigAdapterService(IEnumerable<IComponentConfigAdapter> adapters)
    {
        _adapters = adapters?.ToList() ?? throw new ArgumentNullException(nameof(adapters));
    }

    public IReadOnlyList<ComponentConfigAdapterInfo> List()
        => _adapters.Select(a => new ComponentConfigAdapterInfo
        {
            ComponentId = a.ComponentId,
            ComponentName = a.ComponentName,
            FilePath = a.FilePath,
            Description = a.Description,
        }).ToList();

    public IReadOnlyList<ComponentConfigPreview> PreviewAll(ThemeDocument theme, IReadOnlyList<Domain.Components.ComponentState> states)
        => _adapters.Select(a => Preview(a.ComponentId, theme, states)).ToList();

    public ComponentConfigPreview Preview(string componentId, ThemeDocument theme, IReadOnlyList<Domain.Components.ComponentState> states)
    {
        var adapter = Find(componentId);
        var installed = IsInstalled(componentId, states);
        var running = IsRunning(componentId, states);
        return adapter.Preview(theme, installed, running);
    }

    public ComponentConfigApplyResult Apply(string componentId, ThemeDocument theme, IReadOnlyList<Domain.Components.ComponentState> states)
        => Apply(Find(componentId), theme, states);

    public IReadOnlyList<string> Backups(string componentId) => Find(componentId).ListBackups();

    public ComponentConfigApplyResult Restore(string componentId, string backupPath, IReadOnlyList<Domain.Components.ComponentState> states)
    {
        var adapter = Find(componentId);
        var running = IsRunning(componentId, states);
        return adapter.Restore(backupPath, running);
    }

    public IReadOnlyList<ComponentConfigApplyResult> ApplyAll(ThemeDocument theme, IReadOnlyList<Domain.Components.ComponentState> states)
        => _adapters.Select(a => Apply(a, theme, states)).ToList();

    private ComponentConfigApplyResult Apply(IComponentConfigAdapter adapter, ThemeDocument theme, IReadOnlyList<Domain.Components.ComponentState> states)
    {
        var installed = IsInstalled(adapter.ComponentId, states);
        var running = IsRunning(adapter.ComponentId, states);
        return adapter.Apply(theme, installed, running);
    }

    private IComponentConfigAdapter Find(string componentId)
    {
        var adapter = _adapters.FirstOrDefault(a => string.Equals(a.ComponentId, componentId, StringComparison.OrdinalIgnoreCase));
        return adapter ?? throw new InvalidOperationException($"没有组件配置适配器：{componentId}");
    }

    private static bool IsInstalled(string componentId, IReadOnlyList<Domain.Components.ComponentState> states)
        => states.Any(s => string.Equals(s.Id, componentId, StringComparison.OrdinalIgnoreCase) && s.Installed);

    private static bool IsRunning(string componentId, IReadOnlyList<Domain.Components.ComponentState> states)
        => states.Any(s => string.Equals(s.Id, componentId, StringComparison.OrdinalIgnoreCase) && s.Running);
}
