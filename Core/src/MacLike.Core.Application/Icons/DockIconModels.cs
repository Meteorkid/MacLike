using System;
using System.Collections.Generic;

namespace MacLike.Core.Application.Icons;

/// <summary>一个可接入 Dock 的图标资源；只描述路径，不读第三方配置。</summary>
public sealed record DockIconPack(string Id, string Name, string IconPath);

public sealed class DockIconMatch
{
    public required string Label { get; init; }

    public required string Path { get; init; }

    public required string CurrentIcon { get; init; }

    public required string MatchReason { get; init; }

    public required int LineNumber { get; init; }
}

/// <summary>LiquiDock items.txt 的只读预览；不创建备份、不写文件。</summary>
public sealed class DockIconPreview
{
    public required string ItemsPath { get; init; }

    public required bool FileExists { get; init; }

    public required IReadOnlyList<DockIconMatch> Matches { get; init; }

    public required string StatusText { get; init; }

    public bool CanApply => FileExists && Matches.Count > 0;
}

public sealed class DockIconApplyResult
{
    public required bool Applied { get; init; }

    public required string ItemsPath { get; init; }

    public required string Message { get; init; }

    public string? BackupPath { get; init; }

    public int ChangedCount { get; init; }
}
