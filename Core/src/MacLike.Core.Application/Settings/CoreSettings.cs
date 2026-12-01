using System;

namespace MacLike.Core.Application.Settings;

/// <summary>Core 自身的设置（不是主题）。和主题分开，避免把 UI 偏好混进设计 token。</summary>
public sealed class CoreSettings
{
    public int SchemaVersion { get; set; } = 1;

    public bool FirstRunCompleted { get; set; }

    public bool StartWithWindows { get; set; } = true;

    public string LastExportDirectory { get; set; } = string.Empty;

    public DateTime? LastCheckUtc { get; set; }
}
