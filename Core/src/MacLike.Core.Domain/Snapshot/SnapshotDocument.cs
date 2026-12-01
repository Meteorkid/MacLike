using System;
using System.Collections.Generic;
using MacLike.Core.Domain.Theme;

namespace MacLike.Core.Domain.Snapshot;

public sealed record SnapshotStartupEntry(string Name, string TargetPath);

public sealed record SnapshotComponentState(string Id, bool Installed, bool StartupEnabled);

/// <summary>
/// 生效前快照：记录主题、我们管理的开机启动项、组件状态。
/// 还原只回滚 MacLike 自己改过的东西，不碰用户其它启动项。
/// </summary>
public sealed class SnapshotDocument
{
    public int SchemaVersion { get; set; } = 1;

    public string Name { get; set; } = string.Empty;

    public DateTime CapturedAtUtc { get; set; } = DateTime.UtcNow;

    public ThemeDocument Theme { get; set; } = ThemeDocument.CreateDefault();

    public List<SnapshotStartupEntry> StartupEntries { get; set; } = new();

    public List<SnapshotComponentState> Components { get; set; } = new();

    public string FileName { get; set; } = string.Empty;

    public string DisplayName => string.IsNullOrWhiteSpace(FileName) ? Name : FileName;
}
