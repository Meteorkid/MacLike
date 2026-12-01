using System;
using System.Collections.Generic;
using System.Linq;
using MacLike.Core.Domain.Theme;

namespace MacLike.Core.Application.Services;

/// <summary>主题解析后的"可执行版本"：具体数值 + 每个组件该用什么参数。</summary>
public sealed class ResolvedTheme
{
    public required ThemeDocument Theme { get; init; }

    public required string DockProviderId { get; init; }

    public required string DockProviderName { get; init; }

    public bool UsesWindhawkDock => DockProviderId == "windhawk";

    public bool UsesWindhawkMenuBar { get; init; }

    public int DockPadding { get; init; }

    public int IconGap { get; init; }

    public double EffectiveMagnify { get; init; }

    public int AnimationMs { get; init; }

    public IReadOnlyList<string> RequiredComponentIds { get; init; } = Array.Empty<string>();

    public IReadOnlyDictionary<string, string> ComponentHints { get; init; } = new Dictionary<string, string>();
}

/// <summary>
/// 单一真源到各组件建议值的映射层。
/// 只做"解析 + 给建议"，不猜测第三方的私有配置格式；
/// 自动应用的部分由 Infrastructure 的 adapter 决定能力等级。
/// </summary>
public static class ThemeResolver
{
    private static readonly Dictionary<string, (string Id, string Name)> Providers = new(StringComparer.OrdinalIgnoreCase)
    {
        ["muelle"] = ("muelle", "Muelle"),
        ["liquidock"] = ("liquidock", "LiquiDock"),
        ["frostdock"] = ("frostdock", "FrostDock"),
        ["macwin"] = ("macwin", "MacWin"),
        ["windhawk"] = ("windhawk", "Windhawk · Mac Island & Dock"),
    };

    public static ResolvedTheme Resolve(ThemeDocument theme)
    {
        ArgumentNullException.ThrowIfNull(theme);

        var provider = theme.Targets.DockProvider;
        var (dockId, dockName) = Providers.TryGetValue(provider, out var found)
            ? found
            : (provider, provider);

        var dock = theme.Dock;
        var padding = Math.Max(0, (dock.Height - dock.IconSize) / 2);
        var gap = Math.Max(6, dock.IconSize / 6);

        var required = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { dockId };

        // 菜单栏：Windhawk 自带，Muelle 自带；其余组合需要 Windhawk 提供顶栏。
        var needsWindhawkMenuBar = theme.MenuBar.Enabled
            && dockId is not "windhawk"
            && dockId is not "muelle"
            && theme.Targets.UseWindhawkMenuBar;

        if (needsWindhawkMenuBar || dockId == "windhawk")
        {
            required.Add("windhawk");
        }

        if (theme.Targets.UseAltSnap)
        {
            required.Add("altsnap");
        }

        if (theme.Targets.UseQuickLook)
        {
            required.Add("quicklook");
        }

        var hints = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            [dockId] = $"位置 {dock.Position}，高度 {dock.Height}px，图标 {dock.IconSize}px，悬停放大 {dock.Magnify:0.00}×，内边距 {padding}px"
        };

        if (required.Contains("windhawk") && dockId != "windhawk")
        {
            hints["windhawk"] = BuildWindhawkHint(theme, dockId);
        }
        else if (dockId == "windhawk")
        {
            hints["windhawk"] = BuildWindhawkHint(theme, dockId);
        }

        if (required.Contains("altsnap"))
        {
            hints["altsnap"] = "Alt + 左键拖动 = 移动窗口；Alt + 右键拖动 = 缩放；保持默认即可。";
        }

        if (required.Contains("quicklook"))
        {
            hints["quicklook"] = $"空格键预览；关闭动画时长建议与主题一致（{theme.Motion.DurationMs}ms）。";
        }

        return new ResolvedTheme
        {
            Theme = theme,
            DockProviderId = dockId,
            DockProviderName = dockName,
            UsesWindhawkMenuBar = needsWindhawkMenuBar || dockId == "windhawk",
            DockPadding = padding,
            IconGap = gap,
            EffectiveMagnify = Math.Clamp(dock.Magnify, 1.0, 1.8),
            AnimationMs = theme.Motion.DurationMs,
            RequiredComponentIds = required.ToList(),
            ComponentHints = hints,
        };
    }

    private static string BuildWindhawkHint(ThemeDocument theme, string dockId)
    {
        var menu = theme.MenuBar.Enabled
            ? $"开（高 {theme.MenuBar.Height}px，时钟 {(theme.MenuBar.ShowClock ? "显示" : "隐藏")}，电池 {(theme.MenuBar.ShowBattery ? "显示" : "隐藏")}）"
            : "关";
        var dockPart = dockId == "windhawk"
            ? $"Dock 位置 {theme.Dock.Position}，高度 {theme.Dock.Height}px，图标 {theme.Dock.IconSize}px，放大 {theme.Dock.Magnify:0.00}×"
            : "只启用菜单栏（Mac Island & Dock 里把 Dock 部分关掉，避免和独立 Dock 冲突）";
        return $"{dockPart}；菜单栏：{menu}；最小化动画 {theme.Motion.DurationMs}ms {theme.Motion.Easing}。";
    }
}
