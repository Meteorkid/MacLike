using System;
using System.Collections.Generic;
using System.Linq;

namespace MacLike.Core.Domain.Components;

public enum ComponentGroup
{
    Unknown = 0,
    Core = 1,
    Dock = 2,
    Tool = 3,
    Search = 4,
    Share = 5,
}

/// <summary>
/// 组件描述：由 MacLike 安装包的 manifest.json 映射而来，
/// 不在这里写死地址，避免和安装器两头维护。
/// </summary>
public sealed class ComponentDescriptor
{
    public required string Id { get; init; }

    public required string Name { get; init; }

    public ComponentGroup Group { get; init; } = ComponentGroup.Unknown;

    /// <summary>installer | zip | portable | msi | manual-zip</summary>
    public string Kind { get; init; } = "installer";

    public string Exe { get; init; } = string.Empty;

    public string Dir { get; init; } = string.Empty;

    public string Proc { get; init; } = string.Empty;

    public string Display { get; init; } = string.Empty;

    public bool Startup { get; init; }

    public bool NeedsAdmin { get; init; }

    public string License { get; init; } = string.Empty;

    public string Repo { get; init; } = string.Empty;

    public string Description { get; init; } = string.Empty;

    public double SizeMb { get; init; }

    /// <summary>传给 MacLike.ps1 的动作，例如 "dock -Dock muelle"。</summary>
    public string InstallAction { get; init; } = string.Empty;

    public bool IsDock => Group == ComponentGroup.Dock;

    public static ComponentGroup ParseGroup(string? raw) => raw?.Trim().ToLowerInvariant() switch
    {
        "core" => ComponentGroup.Core,
        "dock" => ComponentGroup.Dock,
        "tool" => ComponentGroup.Tool,
        "search" => ComponentGroup.Search,
        "share" => ComponentGroup.Share,
        _ => ComponentGroup.Unknown,
    };

    /// <summary>从组件 id 推导安装动作，保证 Core 和安装脚本说同一套话。</summary>
    public static string ResolveInstallAction(string id) => id switch
    {
        "windhawk" or "altsnap" => "core",
        "liquidock" => "dock -Dock liquidock",
        "muelle" => "dock -Dock muelle",
        "frostdock" => "dock -Dock frostdock",
        "macwin" => "dock -Dock macwin",
        "quicklook" => "quicklook",
        "wallpaper" => "wallpaper",
        "cursors" => "cursor",
        "flow" => "flow",
        "localsend" => "localsend",
        _ => string.Empty,
    };
}

public sealed class ComponentCatalog
{
    private readonly List<ComponentDescriptor> _components;

    public ComponentCatalog(IEnumerable<ComponentDescriptor> components)
    {
        _components = components?.ToList() ?? throw new ArgumentNullException(nameof(components));
    }

    public IReadOnlyList<ComponentDescriptor> Components => _components;

    public ComponentDescriptor? Find(string id)
        => _components.FirstOrDefault(c => string.Equals(c.Id, id, StringComparison.OrdinalIgnoreCase));

    public IEnumerable<ComponentDescriptor> ByGroup(ComponentGroup group)
        => _components.Where(c => c.Group == group);

    public static ComponentCatalog Empty { get; } = new(Array.Empty<ComponentDescriptor>());
}
