using MacLike.Core.Domain.Common;
using MacLike.Core.Domain.Theme;
using Xunit;

namespace MacLike.Core.Tests;

public sealed class ThemeValidationTests
{
    [Fact]
    public void DefaultTheme_IsValid()
    {
        var result = ThemeValidator.Validate(ThemeDocument.CreateDefault());

        Assert.True(result.IsValid);
        Assert.Equal(0, result.ErrorCount);
    }

    [Fact]
    public void NullTheme_IsError()
    {
        var result = ThemeValidator.Validate(null);

        Assert.False(result.IsValid);
        Assert.Contains(result.Issues, i => i.Code == "THEME_NULL");
    }

    [Theory]
    [InlineData("0A84FF")]
    [InlineData("#0A84F")]
    [InlineData("#GGGGGG")]
    public void BadAccent_IsError(string accent)
    {
        var theme = ThemeDocument.CreateDefault();
        theme.Appearance.Accent = accent;

        var result = ThemeValidator.Validate(theme);

        Assert.False(result.IsValid);
        Assert.Contains(result.Issues, i => i.Code == "THEME_ACCENT" && i.Severity == Severity.Error);
    }

    [Fact]
    public void DockIconBiggerThanDock_IsError()
    {
        var theme = ThemeDocument.CreateDefault();
        theme.Dock.Height = 40;
        theme.Dock.IconSize = 64;

        var result = ThemeValidator.Validate(theme);

        Assert.Contains(result.Issues, i => i.Code == "THEME_DOCK_ICON_OVERFLOW");
        Assert.False(result.IsValid);
    }

    [Theory]
    [InlineData(30)]
    [InlineData(100)]
    public void DockHeightOutOfRange_IsError(int height)
    {
        var theme = ThemeDocument.CreateDefault();
        theme.Dock.Height = height;

        var result = ThemeValidator.Validate(theme);

        Assert.Contains(result.Issues, i => i.Code == "THEME_DOCK_HEIGHT");
    }

    [Fact]
    public void UnknownProvider_IsError()
    {
        var theme = ThemeDocument.CreateDefault();
        theme.Targets.DockProvider = "my-dock";

        var result = ThemeValidator.Validate(theme);

        Assert.False(result.IsValid);
        Assert.Contains(result.Issues, i => i.Code == "THEME_DOCK_PROVIDER");
    }

    [Fact]
    public void DockWithoutMenuBarProvider_IsWarning()
    {
        var theme = ThemeDocument.CreateDefault();
        theme.Targets.DockProvider = "frostdock";
        theme.MenuBar.Enabled = true;
        theme.Targets.UseWindhawkMenuBar = false;

        var result = ThemeValidator.Validate(theme);

        Assert.True(result.IsValid);
        Assert.Contains(result.Issues, i => i.Code == "THEME_MENUBAR_PROVIDER" && i.Severity == Severity.Warning);
    }

    [Fact]
    public void BadMotionDuration_IsError()
    {
        var theme = ThemeDocument.CreateDefault();
        theme.Motion.DurationMs = 50;

        var result = ThemeValidator.Validate(theme);

        Assert.Contains(result.Issues, i => i.Code == "THEME_MOTION_DURATION");
    }
}
