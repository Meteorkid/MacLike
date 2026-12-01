using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json.Nodes;
using MacLike.Core.Application.Abstractions;
using MacLike.Core.Domain.Theme;

namespace MacLike.Core.Application.Adapters;

/// <summary>
/// Flow Launcher 的公开 Settings.json（%APPDATA%\FlowLauncher\Settings\Settings.json）。
/// 只改背景材质、阴影和动效；不猜主题名、配色方案或插件数据。
/// </summary>
public sealed class FlowLauncherConfigAdapter : JsonThemeConfigAdapter
{
    public FlowLauncherConfigAdapter(
        IFileSystem files,
        ILogService log,
        string? filePath = null,
        string? backupDirectory = null)
        : base(
            files,
            log,
            "flow",
            "Flow Launcher",
            filePath ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "FlowLauncher", "Settings", "Settings.json"),
            backupDirectory ?? DefaultBackupDirectory(),
            "Flow Launcher Settings.json（背景材质、阴影、动效时长）")
    {
    }

    protected override IReadOnlyList<AdapterSetting> BuildSettings(ThemeDocument theme, JsonObject root)
    {
        var backdrop = theme.Appearance.Blur switch
        {
            "none" => 0,
            "mica" => 2,
            _ => 1,
        };
        var backdropName = backdrop switch
        {
            0 => "None",
            1 => "Acrylic",
            _ => "Mica",
        };
        var useAnimation = theme.Motion.Minimize != "none";
        var duration = Math.Clamp(theme.Motion.DurationMs, 100, 800);

        return new List<AdapterSetting>
        {
            new("UseDropShadowEffect", "窗口阴影", JsonValue.Create(theme.Appearance.Blur != "none"),
                theme.Appearance.Blur == "none" ? "主题关闭模糊，同时关闭阴影" : "保留 macOS 风格层次"),
            new("BackdropType", "背景材质", JsonValue.Create(backdrop),
                $"主题 blur={theme.Appearance.Blur} 映射为 {backdropName}（Flow 枚举 {backdrop}）"),
            new("UseAnimation", "界面动效", JsonValue.Create(useAnimation),
                useAnimation ? "主题未关闭动效" : "主题最小化方式为 none"),
            new("AnimationSpeed", "动效速度", JsonValue.Create("Custom"),
                "用 Flow 的自定义时长精确对齐 theme.json"),
            new("CustomAnimationLength", "自定义时长", JsonValue.Create(duration),
                $"来自主题 {theme.Motion.DurationMs}ms，Flow 限制 100–800ms"),
        };
    }

    protected override string DescribeValue(string key, JsonNode? value)
    {
        if (value is null)
        {
            return "(默认)";
        }

        if (key == "BackdropType" && value is JsonValue backdropValue && backdropValue.TryGetValue<int>(out var backdrop))
        {
            return backdrop switch
            {
                0 => "None（无）",
                1 => "Acrylic（亚克力）",
                2 => "Mica（云母）",
                3 => "MicaAlt（云母 Alt）",
                _ => backdrop.ToString(),
            };
        }

        if (key == "AnimationSpeed" && value is JsonValue speedValue && speedValue.TryGetValue<string>(out var speed))
        {
            return speed == "Custom" ? "Custom（自定义）" : speed;
        }

        return base.DescribeValue(key, value);
    }

    private static string DefaultBackupDirectory()
        => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "MacLike",
            "backups",
            "components",
            "flow");
}
