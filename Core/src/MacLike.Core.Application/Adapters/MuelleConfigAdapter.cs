using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json.Nodes;
using MacLike.Core.Application.Abstractions;
using MacLike.Core.Domain.Theme;

namespace MacLike.Core.Application.Adapters;

/// <summary>
/// Muelle 的公开配置格式（%APPDATA%\Muelle\config.json）。
/// 字段名来自 Muelle 的 muelle-config 模型；只写 Dock 相关字段，保留 pinned、groups 等未知键。
/// </summary>
public sealed class MuelleConfigAdapter : JsonThemeConfigAdapter
{
    public MuelleConfigAdapter(
        IFileSystem files,
        ILogService log,
        string? filePath = null,
        string? backupDirectory = null)
        : base(
            files,
            log,
            "muelle",
            "Muelle Dock",
            filePath ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Muelle", "config.json"),
            backupDirectory ?? DefaultBackupDirectory(),
            "Muelle 官方 config.json（Dock 图标、位置、自动隐藏、Genie、菜单栏、玻璃外观）")
    {
    }

    protected override IReadOnlyList<AdapterSetting> BuildSettings(ThemeDocument theme, JsonObject root)
    {
        var iconSize = Math.Clamp(theme.Dock.IconSize, 32, 96);
        var magnify = theme.Dock.Magnify > 1.0;
        var magnified = Math.Clamp((int)Math.Round(iconSize * theme.Dock.Magnify), iconSize, 160);

        var appearance = theme.Appearance.Blur switch
        {
            "mica" => "liquidGlass",
            "acrylic" or "blur" => "frosted",
            _ => "auto",
        };

        var genieSpeed = theme.Motion.DurationMs <= 260
            ? "faster"
            : theme.Motion.DurationMs <= 420
                ? "fast"
                : "normal";

        return new List<AdapterSetting>
        {
            new("iconSize", "图标尺寸", JsonValue.Create(iconSize),
                iconSize == theme.Dock.IconSize ? "Muelle 32–96px" : $"Muelle 限制 32–96px（主题为 {theme.Dock.IconSize}）"),
            new("magnification", "悬停放大", JsonValue.Create(magnify),
                theme.Dock.Magnify > 1.0 ? $"主题放大 {theme.Dock.Magnify:0.00}×" : "主题未启用放大"),
            new("magnifiedSize", "放大后尺寸", JsonValue.Create(magnified),
                $"按 {iconSize}px × {theme.Dock.Magnify:0.00} 计算，最高 160px"),
            new("dockPosition", "Dock 位置", JsonValue.Create(theme.Dock.Position),
                "bottom / left / right"),
            new("autoHide", "自动隐藏", JsonValue.Create(theme.Dock.AutoHide),
                "主题关闭时 Dock 常驻"),
            new("smartHide", "智能隐藏", JsonValue.Create(false),
                "主题使用固定 autoHide，不让窗口遮挡触发隐藏"),
            new("genie", "Genie 动画", JsonValue.Create(theme.Motion.Minimize == "genie"),
                theme.Motion.Minimize == "genie" ? "主题最小化方式为 genie" : "Muelle 只支持 Genie 开/关"),
            new("genieSpeed", "Genie 速度", JsonValue.Create(genieSpeed),
                $"由 {theme.Motion.DurationMs}ms 映射为 Muelle 的 {genieSpeed}"),
            new("menuBar", "菜单栏", JsonValue.Create(theme.MenuBar.Enabled),
                "顶部菜单栏"),
            new("appearance", "外观材质", JsonValue.Create(appearance),
                $"主题 blur={theme.Appearance.Blur} 映射为 {appearance}"),
        };
    }

    protected override string DescribeValue(string key, JsonNode? value)
    {
        if (value is null)
        {
            return "(默认)";
        }

        if (key == "dockPosition" && value is JsonValue positionValue && positionValue.TryGetValue<string>(out var position))
        {
            return position switch
            {
                "bottom" => "底部",
                "left" => "左侧",
                "right" => "右侧",
                _ => position,
            };
        }

        if (key == "appearance" && value is JsonValue appearanceValue && appearanceValue.TryGetValue<string>(out var appearance))
        {
            return appearance switch
            {
                "frosted" => "frosted（磨砂玻璃）",
                "liquidGlass" => "liquidGlass（液态玻璃）",
                "auto" => "auto（跟随系统）",
                _ => appearance,
            };
        }

        if (key == "genieSpeed" && value is JsonValue speedValue && speedValue.TryGetValue<string>(out var speed))
        {
            return speed switch
            {
                "faster" => "faster（约 250ms）",
                "fast" => "fast（约 350ms）",
                "normal" => "normal（约 500ms）",
                _ => speed,
            };
        }

        return base.DescribeValue(key, value);
    }

    private static string DefaultBackupDirectory()
        => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "MacLike",
            "backups",
            "components",
            "muelle");
}
