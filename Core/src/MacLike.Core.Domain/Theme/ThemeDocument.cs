using System;
using System.Collections.Generic;

namespace MacLike.Core.Domain.Theme;

/// <summary>
/// 主题文档：所有组件配置的唯一真源。
/// 版本化（SchemaVersion），便于后续迁移。
/// </summary>
public sealed class ThemeDocument
{
    public int SchemaVersion { get; set; } = 1;

    public string Name { get; set; } = "MacLike Default";

    public AppearanceOptions Appearance { get; set; } = new();

    public DockOptions Dock { get; set; } = new();

    public MenuBarOptions MenuBar { get; set; } = new();

    public MotionOptions Motion { get; set; } = new();

    public TargetOptions Targets { get; set; } = new();

    public static ThemeDocument CreateDefault() => new ThemeDocument();

    /// <summary>深拷贝，避免编辑器里改一半污染当前生效配置。</summary>
    public ThemeDocument Clone() => new ThemeDocument
    {
        SchemaVersion = SchemaVersion,
        Name = Name,
        Appearance = Appearance.Clone(),
        Dock = Dock.Clone(),
        MenuBar = MenuBar.Clone(),
        Motion = Motion.Clone(),
        Targets = Targets.Clone(),
    };
}

public sealed class AppearanceOptions
{
    /// <summary>#RRGGBB</summary>
    public string Accent { get; set; } = "#0A84FF";

    /// <summary>窗口/卡片圆角（0–24 px）</summary>
    public int CornerRadius { get; set; } = 12;

    public string Font { get; set; } = "Segoe UI Variable";

    /// <summary>none | blur | acrylic | mica</summary>
    public string Blur { get; set; } = "acrylic";

    public AppearanceOptions Clone() => MemberwiseClone() as AppearanceOptions ?? new AppearanceOptions();
}

public sealed class DockOptions
{
    /// <summary>bottom | left | right</summary>
    public string Position { get; set; } = "bottom";

    /// <summary>Dock 总高度（40–96 px）</summary>
    public int Height { get; set; } = 64;

    /// <summary>图标边长（24–64 px）</summary>
    public int IconSize { get; set; } = 48;

    /// <summary>悬停放大倍数（1.0–1.8）</summary>
    public double Magnify { get; set; } = 1.35;

    public bool AutoHide { get; set; }

    public DockOptions Clone() => MemberwiseClone() as DockOptions ?? new DockOptions();
}

public sealed class MenuBarOptions
{
    public bool Enabled { get; set; } = true;

    /// <summary>顶栏高度（22–40 px）</summary>
    public int Height { get; set; } = 28;

    public bool ShowClock { get; set; } = true;

    public bool ShowBattery { get; set; } = true;

    public bool ShowControlCenter { get; set; } = true;

    public MenuBarOptions Clone() => MemberwiseClone() as MenuBarOptions ?? new MenuBarOptions();
}

public sealed class MotionOptions
{
    /// <summary>genie | scale | fade | none</summary>
    public string Minimize { get; set; } = "genie";

    /// <summary>动画时长（100–800 ms）</summary>
    public int DurationMs { get; set; } = 320;

    /// <summary>linear | ease-out | ease-in-out</summary>
    public string Easing { get; set; } = "ease-out";

    public MotionOptions Clone() => MemberwiseClone() as MotionOptions ?? new MotionOptions();
}

public sealed class TargetOptions
{
    /// <summary>muelle | liquidock | frostdock | macwin | windhawk</summary>
    public string DockProvider { get; set; } = "muelle";

    public bool UseWindhawkMenuBar { get; set; } = true;

    public bool UseAltSnap { get; set; } = true;

    public bool UseQuickLook { get; set; } = true;

    public TargetOptions Clone() => MemberwiseClone() as TargetOptions ?? new TargetOptions();
}

public static class ThemeDefaults
{
    public const string Accent = "#0A84FF";

    public static IReadOnlyList<string> DockPositions { get; } = new[] { "bottom", "left", "right" };

    public static IReadOnlyList<string> DockProviders { get; } = new[] { "muelle", "liquidock", "frostdock", "macwin", "windhawk" };

    public static IReadOnlyList<string> BlurModes { get; } = new[] { "none", "blur", "acrylic", "mica" };

    public static IReadOnlyList<string> MinimizeModes { get; } = new[] { "genie", "scale", "fade", "none" };

    public static IReadOnlyList<string> Easings { get; } = new[] { "linear", "ease-out", "ease-in-out" };
}
