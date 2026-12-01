using System;
using System.Collections.Generic;
using System.Linq;
using MacLike.Core.Domain.Common;
using MacLike.Core.Domain.Host;

namespace MacLike.Core.Domain.Health;

public enum HealthArea
{
    System = 0,
    Theme = 1,
    Components = 2,
    Conflicts = 3,
}

public sealed record HealthIssue(
    string Code,
    Severity Severity,
    HealthArea Area,
    string Title,
    string Detail,
    string FixHint = "")
{
    public override string ToString() => $"[{Severity}] {Area}/{Code} {Title}";
}

public sealed class HealthReport
{
    public HealthReport(
        int score,
        SystemProfile system,
        IReadOnlyList<HealthIssue> issues,
        int componentCount,
        int installedCount,
        int runningCount)
    {
        Score = Math.Clamp(score, 0, 100);
        System = system ?? throw new ArgumentNullException(nameof(system));
        Issues = issues ?? throw new ArgumentNullException(nameof(issues));
        ComponentCount = componentCount;
        InstalledCount = installedCount;
        RunningCount = runningCount;
        GeneratedAtUtc = DateTime.UtcNow;
    }

    public int Score { get; }

    public SystemProfile System { get; }

    public IReadOnlyList<HealthIssue> Issues { get; }

    public int ComponentCount { get; }

    public int InstalledCount { get; }

    public int RunningCount { get; }

    public DateTime GeneratedAtUtc { get; }

    public int ErrorCount => Issues.Count(i => i.Severity == Severity.Error);

    public int WarningCount => Issues.Count(i => i.Severity == Severity.Warning);

    public Severity MaxSeverity => Issues.Count == 0 ? Severity.Info : Issues.Max(i => i.Severity);

    public string Grade => Score switch
    {
        >= 90 => "优秀",
        >= 75 => "良好",
        >= 60 => "及格",
        >= 40 => "需要处理",
        _ => "较差",
    };

    public string Summary => Issues.Count == 0
        ? "没有发现需要处理的问题。"
        : $"共 {Issues.Count} 项：{ErrorCount} 个错误、{WarningCount} 个警告。";

    public static HealthReport Empty { get; } = new HealthReport(
        100, SystemProfile.Unknown, Array.Empty<HealthIssue>(), 0, 0, 0);
}
