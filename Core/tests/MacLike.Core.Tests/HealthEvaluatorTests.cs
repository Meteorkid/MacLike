using MacLike.Core.Application.Services;
using MacLike.Core.Domain.Common;
using MacLike.Core.Domain.Theme;
using MacLike.Core.Tests.Fakes;
using Xunit;

namespace MacLike.Core.Tests;

public sealed class HealthEvaluatorTests
{
    [Fact]
    public void EmptyMachine_Scores80WithFourWarnings()
    {
        var theme = ThemeDocument.CreateDefault();
        var states = TestData.DefaultComponents();
        var conflicts = new ConflictAnalyzer().Analyze(new Domain.Conflicts.ConflictContext
        {
            Theme = theme,
            Components = states,
            System = TestData.Profile(),
        });

        var report = new HealthEvaluator().Evaluate(
            theme, states, conflicts, TestData.Profile(), ThemeValidator.Validate(theme));

        Assert.Equal(80, report.Score);
        Assert.Equal("良好", report.Grade);
        Assert.Equal(4, report.WarningCount);
        Assert.Equal(0, report.ErrorCount);
        Assert.Equal(0, report.InstalledCount);
    }

    [Fact]
    public void InvalidTheme_ProducesErrorsAndLowerScore()
    {
        var theme = ThemeDocument.CreateDefault();
        theme.Appearance.Accent = "blue";
        theme.Dock.Height = 30;
        theme.Motion.DurationMs = 10;
        theme.Targets.DockProvider = "nope";

        var states = TestData.DefaultComponents();
        var conflicts = new ConflictAnalyzer().Analyze(new Domain.Conflicts.ConflictContext
        {
            Theme = theme,
            Components = states,
            System = TestData.Profile(),
        });

        var report = new HealthEvaluator().Evaluate(
            theme, states, conflicts, TestData.Profile(), ThemeValidator.Validate(theme));

        Assert.True(report.ErrorCount > 0);
        Assert.True(report.Score < 80);
        Assert.Contains(report.Issues, i => i.Severity == Severity.Error);
    }

    [Fact]
    public void AdminAndWin10_AddsSystemNotes()
    {
        var theme = ThemeDocument.CreateDefault();
        var states = TestData.DefaultComponents();
        var conflicts = new Domain.Conflicts.ConflictReport(System.Array.Empty<Domain.Conflicts.ConflictFinding>());
        var profile = TestData.Profile(build: 19045, admin: false);

        var report = new HealthEvaluator().Evaluate(theme, states, conflicts, profile, ThemeValidator.Validate(theme));

        Assert.Contains(report.Issues, i => i.Code == "SYSTEM_WIN10");
        Assert.Contains(report.Issues, i => i.Code == "SYSTEM_NOT_ADMIN" && i.Severity == Severity.Info);
    }

    [Fact]
    public void InstalledComponents_ReduceMissingWarnings()
    {
        var theme = ThemeDocument.CreateDefault();
        var states = new[]
        {
            TestData.State("muelle", Domain.Components.ComponentGroup.Dock),
            TestData.State("altsnap", Domain.Components.ComponentGroup.Core),
            TestData.State("quicklook", Domain.Components.ComponentGroup.Tool),
        };
        var conflicts = new ConflictAnalyzer().Analyze(new Domain.Conflicts.ConflictContext
        {
            Theme = theme,
            Components = states,
            System = TestData.Profile(),
        });

        var report = new HealthEvaluator().Evaluate(theme, states, conflicts, TestData.Profile(), ThemeValidator.Validate(theme));

        Assert.Equal(3, report.InstalledCount);
        Assert.DoesNotContain(report.Issues, i => i.Code.StartsWith("COMPONENT_MISSING"));
        Assert.Equal(100, report.Score);
    }
}
