using System;
using System.Collections.Generic;
using System.Linq;
using MacLike.Core.Domain.Common;
using MacLike.Core.Domain.Components;
using MacLike.Core.Domain.Conflicts;
using MacLike.Core.Domain.Health;
using MacLike.Core.Domain.Host;
using MacLike.Core.Domain.Theme;

namespace MacLike.Core.Application.Services;

/// <summary>
/// 体检评分器：把主题校验、组件状态、冲突、系统画像合成一份可读报告。
/// 评分规则写死在这里并单测覆盖，避免"拍脑袋分数"。
/// </summary>
public sealed class HealthEvaluator
{
    private const int ThemeErrorPenalty = 15;
    private const int ThemeWarningPenalty = 5;
    private const int ConflictErrorPenalty = 12;
    private const int ConflictWarningPenalty = 5;
    private const int MissingComponentPenalty = 5;
    private const int Win10Penalty = 8;

    private readonly ThemeResolverAccessor _resolver;

    public HealthEvaluator()
        : this(new ThemeResolverAccessor())
    {
    }

    public HealthEvaluator(ThemeResolverAccessor resolver)
    {
        _resolver = resolver ?? throw new ArgumentNullException(nameof(resolver));
    }

    public HealthReport Evaluate(
        ThemeDocument theme,
        IReadOnlyList<ComponentState> components,
        ConflictReport conflicts,
        SystemProfile system,
        ValidationResult validation)
    {
        ArgumentNullException.ThrowIfNull(components);
        ArgumentNullException.ThrowIfNull(conflicts);
        ArgumentNullException.ThrowIfNull(system);
        ArgumentNullException.ThrowIfNull(validation);

        var issues = new List<HealthIssue>();
        var score = 100;

        foreach (var issue in validation.Issues)
        {
            issues.Add(new HealthIssue(issue.Code, issue.Severity, HealthArea.Theme, issue.Path, issue.Message));
            score -= issue.Severity switch
            {
                Severity.Error => ThemeErrorPenalty,
                Severity.Warning => ThemeWarningPenalty,
                _ => 0,
            };
        }

        if (!system.IsWindows11)
        {
            issues.Add(new HealthIssue(
                "SYSTEM_WIN10",
                Severity.Warning,
                HealthArea.System,
                "系统不是 Windows 11",
                $"当前 build {system.BuildNumber}，任务栏类模组不可用。",
                "Win10 上只使用 AltSnap / QuickLook / 壁纸 / 主题包。"));
            score -= Win10Penalty;
        }

        if (!system.IsAdmin)
        {
            issues.Add(new HealthIssue(
                "SYSTEM_NOT_ADMIN",
                Severity.Info,
                HealthArea.System,
                "当前不是管理员",
                "安装 Windhawk / QuickLook 等需要提权，Core 会按需请求。",
                string.Empty));
        }

        foreach (var finding in conflicts.Findings)
        {
            issues.Add(new HealthIssue(
                finding.Code,
                finding.Severity,
                HealthArea.Conflicts,
                finding.Title,
                finding.Detail,
                finding.FixHint));
            score -= finding.Severity switch
            {
                Severity.Error => ConflictErrorPenalty,
                Severity.Warning => ConflictWarningPenalty,
                _ => 0,
            };
        }

        var resolved = _resolver.Resolve(theme);
        var installedIds = components.Where(c => c.Installed).Select(c => c.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var requiredId in resolved.RequiredComponentIds.Where(id => !installedIds.Contains(id)))
        {
            var name = components.FirstOrDefault(c => c.Id == requiredId)?.Name ?? requiredId;
            issues.Add(new HealthIssue(
                "COMPONENT_MISSING_" + requiredId.ToUpperInvariant(),
                Severity.Warning,
                HealthArea.Components,
                $"主题需要 {name}，但还没装",
                $"主题的 Dock 提供方 / 菜单栏 / 输入增强依赖 {name}。",
                "在「组件」页点安装，或运行 MacLike.cmd。"));
            score -= MissingComponentPenalty;
        }

        var installedCount = components.Count(c => c.Installed);
        var runningCount = components.Count(c => c.Running);

        return new HealthReport(
            score,
            system,
            issues.OrderByDescending(i => i.Severity).ToList(),
            components.Count,
            installedCount,
            runningCount);
    }
}

/// <summary>解析器包装，便于测试时替换（当前直接委托静态方法）。</summary>
public sealed class ThemeResolverAccessor
{
    public ResolvedTheme Resolve(ThemeDocument theme) => ThemeResolver.Resolve(theme);
}
