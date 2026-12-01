using System;
using System.Collections.Generic;
using System.Linq;
using MacLike.Core.Domain.Common;
using MacLike.Core.Domain.Host;

namespace MacLike.Core.Domain.Conflicts;

public sealed class ConflictFinding
{
    public required string Code { get; init; }

    public Severity Severity { get; init; } = Severity.Warning;

    public required string Title { get; init; }

    public string Detail { get; init; } = string.Empty;

    public string FixHint { get; init; } = string.Empty;

    public IReadOnlyList<string> Components { get; init; } = Array.Empty<string>();

    /// <summary>是否可以通过"停进程 / 关自启"自动修复。</summary>
    public bool AutoFixable { get; init; }

    /// <summary>自动修复后期望保留的组件（Dock 冲突时使用）。</summary>
    public string PreferredComponentId { get; init; } = string.Empty;

    public override string ToString() => $"[{Severity}] {Code} {Title}";
}

public sealed class ConflictReport
{
    public ConflictReport(IEnumerable<ConflictFinding> findings)
    {
        Findings = findings?.ToList() ?? throw new ArgumentNullException(nameof(findings));
    }

    public IReadOnlyList<ConflictFinding> Findings { get; }

    public bool HasErrors => Findings.Any(f => f.Severity == Severity.Error);

    public Severity MaxSeverity => Findings.Count == 0
        ? Severity.Info
        : Findings.Max(f => f.Severity);

    public static ConflictReport Empty { get; } = new(Array.Empty<ConflictFinding>());
}

/// <summary>冲突分析所需上下文，全部由调用方注入，方便单测。</summary>
public sealed class ConflictContext
{
    public required Theme.ThemeDocument Theme { get; init; }

    public required IReadOnlyList<Components.ComponentState> Components { get; init; }

    public required SystemProfile System { get; init; }

    /// <summary>Windhawk 已安装模组的 id 列表（读不到就留空）。</summary>
    public IReadOnlyList<string> WindhawkMods { get; init; } = Array.Empty<string>();

    /// <summary>开机启动项名称（"MacLike - xxx" 之外的外部项不参与 Dock 仲裁）。</summary>
    public IReadOnlyList<string> StartupEntries { get; init; } = Array.Empty<string>();
}
