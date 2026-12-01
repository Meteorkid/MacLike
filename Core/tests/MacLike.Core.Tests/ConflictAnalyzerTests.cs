using System.Collections.Generic;
using System.Linq;
using MacLike.Core.Application.Services;
using MacLike.Core.Domain.Common;
using MacLike.Core.Domain.Components;
using MacLike.Core.Domain.Conflicts;
using MacLike.Core.Domain.Theme;
using MacLike.Core.Tests.Fakes;
using Xunit;

namespace MacLike.Core.Tests;

public sealed class ConflictAnalyzerTests
{
    private static ConflictContext Context(
        IEnumerable<ComponentState> states,
        ThemeDocument? theme = null,
        IReadOnlyList<string>? mods = null,
        int build = 26200)
        => new()
        {
            Theme = theme ?? ThemeDocument.CreateDefault(),
            Components = states.ToList(),
            System = TestData.Profile(build),
            WindhawkMods = mods ?? new List<string>(),
            StartupEntries = new List<string>(),
        };

    [Fact]
    public void NoDockInstalled_ReportsMissing()
    {
        var report = new ConflictAnalyzer().Analyze(Context(TestData.DefaultComponents()));

        var finding = report.Findings.Single(f => f.Code == "DOCK_MISSING");
        Assert.Equal(Severity.Warning, finding.Severity);
    }

    [Fact]
    public void TwoDocksRunning_IsErrorWithPreferred()
    {
        var states = new[]
        {
            TestData.State("muelle", ComponentGroup.Dock, running: true),
            TestData.State("frostdock", ComponentGroup.Dock, running: true),
        };

        var report = new ConflictAnalyzer().Analyze(Context(states));

        var finding = report.Findings.Single(f => f.Code == "DOCK_MULTIPLE_RUNNING");
        Assert.Equal(Severity.Error, finding.Severity);
        Assert.True(finding.AutoFixable);
        Assert.Equal("muelle", finding.PreferredComponentId);
        Assert.Contains("muelle", finding.Components);
        Assert.True(report.HasErrors);
    }

    [Fact]
    public void MultipleStartupDocks_IsWarning()
    {
        var states = new[]
        {
            TestData.State("muelle", ComponentGroup.Dock, startup: true),
            TestData.State("frostdock", ComponentGroup.Dock, startup: true),
        };

        var report = new ConflictAnalyzer().Analyze(Context(states));

        var finding = report.Findings.Single(f => f.Code == "DOCK_MULTIPLE_STARTUP");
        Assert.Equal(Severity.Warning, finding.Severity);
        Assert.True(finding.AutoFixable);
        Assert.Equal("muelle", finding.PreferredComponentId);
        Assert.Contains(report.Findings, f => f.Code == "DOCK_IDLE");
    }

    [Fact]
    public void WindhawkDockAndAppDock_Conflict()
    {
        var states = new[]
        {
            TestData.State("windhawk", ComponentGroup.Core),
            TestData.State("muelle", ComponentGroup.Dock, running: true),
        };

        var report = new ConflictAnalyzer().Analyze(Context(states, mods: new[] { "mac-island-dock" }));

        Assert.Contains(report.Findings, f => f.Code == "DOCK_WINDHAWK_VS_APP" && f.Severity == Severity.Warning);
    }

    [Fact]
    public void TwoTaskbarMods_IsError()
    {
        var states = new[] { TestData.State("windhawk", ComponentGroup.Core) };

        var report = new ConflictAnalyzer().Analyze(
            Context(states, mods: new[] { "mac-island-dock", "macos-style-dock" }));

        Assert.Contains(report.Findings, f => f.Code == "WINDHAWK_TASKBAR_MODS" && f.Severity == Severity.Error);
    }

    [Fact]
    public void WindhawkOnWindows10_IsError()
    {
        var states = new[] { TestData.State("windhawk", ComponentGroup.Core) };

        var report = new ConflictAnalyzer().Analyze(Context(states, build: 19045));

        Assert.Contains(report.Findings, f => f.Code == "WINDHAWK_ON_WIN10" && f.Severity == Severity.Error);
    }

    [Fact]
    public void ThemeDockNotInstalled_IsWarning()
    {
        var theme = ThemeDocument.CreateDefault();
        theme.Targets.DockProvider = "muelle";
        var states = new[] { TestData.State("liquidock", ComponentGroup.Dock) };

        var report = new ConflictAnalyzer().Analyze(Context(states, theme));

        Assert.Contains(report.Findings, f => f.Code == "DOCK_THEME_NOT_INSTALLED");
    }

    [Fact]
    public void GestureMod_EmitsInfo()
    {
        var states = new[] { TestData.State("windhawk", ComponentGroup.Core) };

        var report = new ConflictAnalyzer().Analyze(
            Context(states, mods: new[] { "macos-gestures-mission-control" }));

        var finding = report.Findings.Single(f => f.Code == "GESTURE_SYSTEM_CONFLICT");
        Assert.Equal(Severity.Info, finding.Severity);
    }
}
