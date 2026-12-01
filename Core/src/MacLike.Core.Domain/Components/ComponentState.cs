using System;

namespace MacLike.Core.Domain.Components;

/// <summary>运行时快照：某个组件当前装没装、跑没跑、有没有开机自启。</summary>
public sealed class ComponentState
{
    public required ComponentDescriptor Descriptor { get; init; }

    public bool Installed { get; set; }

    public bool Running { get; set; }

    public bool StartupEnabled { get; set; }

    public string ResolvedPath { get; set; } = string.Empty;

    public string Note { get; set; } = string.Empty;

    public string Id => Descriptor.Id;

    public string Name => Descriptor.Name;

    public ComponentGroup Group => Descriptor.Group;

    public override string ToString()
        => $"{(Installed ? "已装" : "未装")}/{(Running ? "运行" : "停止")}/{(StartupEnabled ? "自启" : "不自启")} {Name}";
}
