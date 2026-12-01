using System;
using System.Collections.Generic;
using System.Linq;
using MacLike.Core.Domain.Common;
using MacLike.Core.Domain.Components;
using MacLike.Core.Domain.Conflicts;

namespace MacLike.Core.Application.Services;

/// <summary>
/// 规则式冲突仲裁器：纯逻辑、不碰系统，所有输入由上下文注入，便于单测。
/// 每条规则都有稳定的 code，UI/CLI 可以据此做一键修复。
/// </summary>
public sealed class ConflictAnalyzer
{
    private static readonly string[] DockPriority = { "muelle", "windhawk", "frostdock", "liquidock", "macwin" };

    public ConflictReport Analyze(ConflictContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        var findings = new List<ConflictFinding>();
        var docks = context.Components.Where(c => c.Group == ComponentGroup.Dock).ToList();
        var installedDocks = docks.Where(d => d.Installed).ToList();
        var runningDocks = docks.Where(d => d.Running).ToList();

        var themeDockId = context.Theme.Targets.DockProvider;
        var preferred = PickPreferred(themeDockId, installedDocks, runningDocks);

        // 1. 一个 Dock 都没装
        if (installedDocks.Count == 0)
        {
            findings.Add(new ConflictFinding
            {
                Code = "DOCK_MISSING",
                Severity = Severity.Warning,
                Title = "还没有可用的 Dock",
                Detail = "主题要求一个 Dock，但当前一个都没装。",
                FixHint = "在「组件」页点安装，或运行 MacLike.cmd 菜单 2 选一个。",
            });
        }

        // 2. 多个 Dock 同时跑
        if (runningDocks.Count > 1)
        {
            findings.Add(new ConflictFinding
            {
                Code = "DOCK_MULTIPLE_RUNNING",
                Severity = Severity.Error,
                Title = $"{runningDocks.Count} 个 Dock 同时在运行",
                Detail = $"运行中：{string.Join("、", runningDocks.Select(d => d.Name))}。它们会互相抢屏幕边缘。",
                FixHint = $"保留 {NameOf(preferred)}，其余停止并取消开机自启。",
                Components = runningDocks.Select(d => d.Id).ToList(),
                AutoFixable = true,
                PreferredComponentId = preferred,
            });
        }

        // 3. 主题选的 Dock 没装
        if (themeDockId != "windhawk" && installedDocks.Count > 0 && installedDocks.All(d => d.Id != themeDockId))
        {
            findings.Add(new ConflictFinding
            {
                Code = "DOCK_THEME_NOT_INSTALLED",
                Severity = Severity.Warning,
                Title = $"主题选的是 {themeDockId}，但它没装",
                Detail = "实际运行的 Dock 和主题配置不一致，会导致尺寸、动效对不上。",
                FixHint = $"装 {themeDockId}，或把主题的 Dock 提供方改成已装的 {installedDocks[0].Name}。",
                Components = installedDocks.Select(d => d.Id).ToList(),
            });
        }
        else if (themeDockId != "windhawk" && runningDocks.Count == 1 && runningDocks[0].Id != themeDockId)
        {
            findings.Add(new ConflictFinding
            {
                Code = "DOCK_DRIFT",
                Severity = Severity.Warning,
                Title = $"运行中的 {runningDocks[0].Name} 与主题不一致",
                Detail = $"主题指定 {themeDockId}，但现在是 {runningDocks[0].Name} 在跑。",
                FixHint = "切换到主题指定的 Dock，或改主题。",
                Components = new[] { runningDocks[0].Id, themeDockId },
                AutoFixable = true,
                PreferredComponentId = themeDockId,
            });
        }

        // 4. 装了 Dock 但没启动
        if (installedDocks.Count > 0 && runningDocks.Count == 0)
        {
            findings.Add(new ConflictFinding
            {
                Code = "DOCK_IDLE",
                Severity = Severity.Info,
                Title = "Dock 已安装但没有运行",
                Detail = "可能是被关掉了，或开机自启没生效。",
                FixHint = "在「组件」页点启动。",
            });
        }

        // 5. Windhawk 的 Dock 和独立 Dock 打架
        var windhawk = context.Components.FirstOrDefault(c => c.Id == "windhawk");
        var mods = context.WindhawkMods ?? Array.Empty<string>();

        if (mods.Contains("mac-island-dock") && runningDocks.Any(d => d.Id != "windhawk"))
        {
            findings.Add(new ConflictFinding
            {
                Code = "DOCK_WINDHAWK_VS_APP",
                Severity = Severity.Warning,
                Title = "Windhawk 的 Dock 和独立 Dock 同时开着",
                Detail = "Mac Island & Dock 自带 Dock，和 Muelle / LiquiDock 等会重叠。",
                FixHint = "在 Mac Island & Dock 设置里关掉 Dock 部分，只保留菜单栏；或停用独立 Dock。",
                Components = new[] { "windhawk" }.Concat(runningDocks.Select(d => d.Id)).ToList(),
                AutoFixable = true,
                PreferredComponentId = preferred,
            });
        }

        // 6. 任务栏类模组互斥
        if (mods.Contains("mac-island-dock") && mods.Contains("macos-style-dock"))
        {
            findings.Add(new ConflictFinding
            {
                Code = "WINDHAWK_TASKBAR_MODS",
                Severity = Severity.Error,
                Title = "两个任务栏模组同时启用",
                Detail = "Mac Island & Dock 和 MacOS Style Dock 都改写任务栏，同时开会闪烁或错位。",
                FixHint = "在 Windhawk 里只保留一个（推荐 Mac Island & Dock）。",
                Components = new[] { "windhawk" },
            });
        }

        // 7. Mission Control 三指手势提示
        if (mods.Contains("macos-gestures-mission-control"))
        {
            findings.Add(new ConflictFinding
            {
                Code = "GESTURE_SYSTEM_CONFLICT",
                Severity = Severity.Info,
                Title = "记得关掉系统三指手势",
                Detail = "macOS Gestures - Mission Control 与 Windows 自带的三指切换桌面冲突。",
                FixHint = "设置 → 蓝牙和其他设备 → 触控板 → 三指手势，关掉系统项。",
                Components = new[] { "windhawk" },
            });
        }

        // 8. Win10 上跑任务栏模组
        if (!context.System.IsWindows11 && windhawk is { Installed: true })
        {
            findings.Add(new ConflictFinding
            {
                Code = "WINDHAWK_ON_WIN10",
                Severity = Severity.Error,
                Title = "当前系统低于 Windows 11",
                Detail = "任务栏类模组依赖 Win11 的任务栏实现，在 Win10 上会失效甚至导致 explorer 重启。",
                FixHint = "在 Win10 上只用 AltSnap / QuickLook / 壁纸 / 主题包。",
                Components = new[] { "windhawk" },
            });
        }

        // 9. 多个 Dock 都设了开机自启
        var startupDocks = docks.Where(d => d.StartupEnabled).ToList();
        if (startupDocks.Count > 1)
        {
            findings.Add(new ConflictFinding
            {
                Code = "DOCK_MULTIPLE_STARTUP",
                Severity = Severity.Warning,
                Title = $"{startupDocks.Count} 个 Dock 都会开机自启",
                Detail = string.Join("、", startupDocks.Select(d => d.Name)) + " 都会在登录时启动，必然重叠。",
                FixHint = $"只保留 {NameOf(preferred)} 的自启。",
                Components = startupDocks.Select(d => d.Id).ToList(),
                AutoFixable = true,
                PreferredComponentId = preferred,
            });
        }

        // 10. 菜单栏需要 Windhawk，但没装
        var windhawkInstalled = windhawk?.Installed == true;
        if (context.Theme.MenuBar.Enabled
            && context.Theme.Targets.UseWindhawkMenuBar
            && themeDockId is not "windhawk" and not "muelle"
            && !windhawkInstalled)
        {
            findings.Add(new ConflictFinding
            {
                Code = "MENUBAR_PROVIDER_MISSING",
                Severity = Severity.Warning,
                Title = "菜单栏没有提供方",
                Detail = "主题开启了顶部菜单栏，但 Muelle 之外只有 Windhawk 能提供，而 Windhawk 没装。",
                FixHint = "装 Windhawk（核心包），或把菜单栏关掉。",
                Components = new[] { "windhawk" },
            });
        }

        return new ConflictReport(findings.OrderByDescending(f => f.Severity).ThenBy(f => f.Code));
    }

    private static string PickPreferred(string themeDockId, IReadOnlyList<ComponentState> installed, IReadOnlyList<ComponentState> running)
    {
        if (running.Any(d => d.Id == themeDockId))
        {
            return themeDockId;
        }

        if (running.Count > 0)
        {
            var byPriority = DockPriority.FirstOrDefault(p => running.Any(d => d.Id == p));
            if (byPriority is not null)
            {
                return byPriority;
            }

            return running[0].Id;
        }

        if (installed.Any(d => d.Id == themeDockId))
        {
            return themeDockId;
        }

        var installedPriority = DockPriority.FirstOrDefault(p => installed.Any(d => d.Id == p));
        return installedPriority ?? installed.FirstOrDefault()?.Id ?? themeDockId;
    }

    private static string NameOf(string id) => id switch
    {
        "muelle" => "Muelle",
        "liquidock" => "LiquiDock",
        "frostdock" => "FrostDock",
        "macwin" => "MacWin",
        "windhawk" => "Windhawk Dock",
        _ => id,
    };
}
