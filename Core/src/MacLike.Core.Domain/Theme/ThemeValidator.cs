using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using MacLike.Core.Domain.Common;

namespace MacLike.Core.Domain.Theme;

public sealed record ValidationIssue(string Code, Severity Severity, string Path, string Message)
{
    public override string ToString() => $"[{Severity}] {Code} ({Path}) {Message}";
}

public sealed class ValidationResult
{
    private readonly List<ValidationIssue> _issues = new();

    public IReadOnlyList<ValidationIssue> Issues => _issues;

    public int ErrorCount => _issues.Count(i => i.Severity == Severity.Error);

    public int WarningCount => _issues.Count(i => i.Severity == Severity.Warning);

    public bool IsValid => ErrorCount == 0;

    public ValidationResult Add(ValidationIssue issue)
    {
        _issues.Add(issue);
        return this;
    }

    public ValidationResult Add(string code, Severity severity, string path, string message)
        => Add(new ValidationIssue(code, severity, path, message));
}

/// <summary>
/// 主题校验器：纯函数、无 IO，可单测。
/// 校验失败即拒绝生效，避免把半截配置写进系统。
/// </summary>
public static class ThemeValidator
{
    private static readonly Regex AccentRegex = new("^#[0-9A-Fa-f]{6}$", RegexOptions.Compiled);

    public static ValidationResult Validate(ThemeDocument? theme)
    {
        var result = new ValidationResult();

        if (theme is null)
        {
            return result.Add("THEME_NULL", Severity.Error, "$", "主题文档为空。");
        }

        if (theme.SchemaVersion != 1)
        {
            result.Add("THEME_SCHEMA", Severity.Error, "schemaVersion",
                $"不支持的 schemaVersion={theme.SchemaVersion}，当前仅支持 1。");
        }

        if (string.IsNullOrWhiteSpace(theme.Name) || theme.Name.Length > 80)
        {
            result.Add("THEME_NAME", Severity.Warning, "name", "主题名称为空或超过 80 字符。");
        }

        ValidateAppearance(theme.Appearance, result);
        ValidateDock(theme.Dock, result);
        ValidateMenuBar(theme.MenuBar, result);
        ValidateMotion(theme.Motion, result);
        ValidateTargets(theme, result);

        return result;
    }

    private static void ValidateAppearance(AppearanceOptions a, ValidationResult r)
    {
        if (a is null)
        {
            r.Add("THEME_APPEARANCE_NULL", Severity.Error, "appearance", "appearance 不能为空。");
            return;
        }

        if (!AccentRegex.IsMatch(a.Accent ?? string.Empty))
        {
            r.Add("THEME_ACCENT", Severity.Error, "appearance.accent", "强调色必须是 #RRGGBB 格式。");
        }

        if (a.CornerRadius is < 0 or > 24)
        {
            r.Add("THEME_RADIUS", Severity.Error, "appearance.cornerRadius", "圆角需在 0–24 px 之间。");
        }

        if (string.IsNullOrWhiteSpace(a.Font) || a.Font.Length > 64)
        {
            r.Add("THEME_FONT", Severity.Warning, "appearance.font", "字体名为空或过长，将回落到系统字体。");
        }

        if (!ThemeDefaults.BlurModes.Contains(a.Blur))
        {
            r.Add("THEME_BLUR", Severity.Error, "appearance.blur",
                $"模糊模式必须是 {string.Join(" / ", ThemeDefaults.BlurModes)}。");
        }
    }

    private static void ValidateDock(DockOptions d, ValidationResult r)
    {
        if (d is null)
        {
            r.Add("THEME_DOCK_NULL", Severity.Error, "dock", "dock 不能为空。");
            return;
        }

        if (!ThemeDefaults.DockPositions.Contains(d.Position))
        {
            r.Add("THEME_DOCK_POSITION", Severity.Error, "dock.position",
                $"Dock 位置必须是 {string.Join(" / ", ThemeDefaults.DockPositions)}。");
        }

        if (d.Height is < 40 or > 96)
        {
            r.Add("THEME_DOCK_HEIGHT", Severity.Error, "dock.height", "Dock 高度需在 40–96 px 之间。");
        }

        if (d.IconSize is < 24 or > 64)
        {
            r.Add("THEME_DOCK_ICON", Severity.Error, "dock.iconSize", "图标边长需在 24–64 px 之间。");
        }

        if (d.IconSize > d.Height)
        {
            r.Add("THEME_DOCK_ICON_OVERFLOW", Severity.Error, "dock.iconSize", "图标不能大于 Dock 高度。");
        }

        if (double.IsNaN(d.Magnify) || d.Magnify is < 1.0 or > 1.8)
        {
            r.Add("THEME_DOCK_MAGNIFY", Severity.Error, "dock.magnify", "放大倍数需在 1.0–1.8 之间。");
        }
    }

    private static void ValidateMenuBar(MenuBarOptions m, ValidationResult r)
    {
        if (m is null)
        {
            r.Add("THEME_MENUBAR_NULL", Severity.Error, "menuBar", "menuBar 不能为空。");
            return;
        }

        if (m.Height is < 22 or > 40)
        {
            r.Add("THEME_MENUBAR_HEIGHT", Severity.Error, "menuBar.height", "顶栏高度需在 22–40 px 之间。");
        }
    }

    private static void ValidateMotion(MotionOptions m, ValidationResult r)
    {
        if (m is null)
        {
            r.Add("THEME_MOTION_NULL", Severity.Error, "motion", "motion 不能为空。");
            return;
        }

        if (!ThemeDefaults.MinimizeModes.Contains(m.Minimize))
        {
            r.Add("THEME_MOTION_MODE", Severity.Error, "motion.minimize",
                $"最小化动画必须是 {string.Join(" / ", ThemeDefaults.MinimizeModes)}。");
        }

        if (m.DurationMs is < 100 or > 800)
        {
            r.Add("THEME_MOTION_DURATION", Severity.Error, "motion.durationMs", "动画时长需在 100–800 ms 之间。");
        }

        if (!ThemeDefaults.Easings.Contains(m.Easing))
        {
            r.Add("THEME_MOTION_EASING", Severity.Error, "motion.easing",
                $"缓动必须是 {string.Join(" / ", ThemeDefaults.Easings)}。");
        }
    }

    private static void ValidateTargets(ThemeDocument theme, ValidationResult r)
    {
        var t = theme.Targets;
        if (t is null)
        {
            r.Add("THEME_TARGETS_NULL", Severity.Error, "targets", "targets 不能为空。");
            return;
        }

        if (!ThemeDefaults.DockProviders.Contains(t.DockProvider))
        {
            r.Add("THEME_DOCK_PROVIDER", Severity.Error, "targets.dockProvider",
                $"Dock 提供方必须是 {string.Join(" / ", ThemeDefaults.DockProviders)}。");
            return;
        }

        if (t.DockProvider == "windhawk" && !theme.MenuBar.Enabled)
        {
            r.Add("THEME_WINDHAWK_NO_MENUBAR", Severity.Info, "targets.dockProvider",
                "选了 Windhawk Dock 但菜单栏关闭：Mac Island & Dock 会同时提供两者，建议开启菜单栏。");
        }

        if (t.DockProvider is "liquidock" or "frostdock" or "macwin"
            && theme.MenuBar.Enabled
            && !t.UseWindhawkMenuBar)
        {
            r.Add("THEME_MENUBAR_PROVIDER", Severity.Warning, "targets.useWindhawkMenuBar",
                "该 Dock 不提供顶部菜单栏，菜单栏需要 Windhawk 或 Muelle 才能显示。");
        }
    }
}
