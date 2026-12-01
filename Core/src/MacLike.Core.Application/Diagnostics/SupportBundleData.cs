using System;
using System.Collections.Generic;
using MacLike.Core.Application.Adapters;
using MacLike.Core.Domain.Components;
using MacLike.Core.Domain.Conflicts;
using MacLike.Core.Domain.Health;
using MacLike.Core.Domain.Host;
using MacLike.Core.Domain.Snapshot;
using MacLike.Core.Domain.Theme;
using MacLike.Core.Application.Settings;

namespace MacLike.Core.Application.Diagnostics;

/// <summary>诊断包只拿"排障需要的数据"，不复制第三方配置，也不展开快照内容。</summary>
public sealed class SupportBundleData
{
    public required SystemProfile System { get; init; }

    public required ThemeDocument Theme { get; init; }

    public required CoreSettings Settings { get; init; }

    public required HealthReport Health { get; init; }

    public required ConflictReport Conflicts { get; init; }

    public required IReadOnlyList<ComponentState> Components { get; init; }

    public IReadOnlyList<ComponentConfigPreview> Adapters { get; init; } = Array.Empty<ComponentConfigPreview>();

    public required IReadOnlyList<SnapshotDocument> Snapshots { get; init; }

    public required string DataRoot { get; init; }

    public string? PackageRoot { get; init; }

    public string Version { get; init; } = string.Empty;
}
