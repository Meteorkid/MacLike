using MacLike.Core.Application.Services;
using MacLike.Core.Domain.Theme;
using Xunit;

namespace MacLike.Core.Tests;

public sealed class ThemeResolverTests
{
    [Fact]
    public void DefaultTheme_ResolvesMuelleWithoutWindhawk()
    {
        var resolved = ThemeResolver.Resolve(ThemeDocument.CreateDefault());

        Assert.Equal("muelle", resolved.DockProviderId);
        Assert.Equal("Muelle", resolved.DockProviderName);
        Assert.False(resolved.UsesWindhawkDock);
        Assert.False(resolved.UsesWindhawkMenuBar);
        Assert.Contains("muelle", resolved.RequiredComponentIds);
        Assert.Contains("altsnap", resolved.RequiredComponentIds);
        Assert.Contains("quicklook", resolved.RequiredComponentIds);
        Assert.DoesNotContain("windhawk", resolved.RequiredComponentIds);
        Assert.Equal(8, resolved.DockPadding);
        Assert.Equal(8, resolved.IconGap);
        Assert.Equal(1.35, resolved.EffectiveMagnify, 3);
        Assert.Equal(320, resolved.AnimationMs);
    }

    [Fact]
    public void FrostDockWithMenuBar_RequiresWindhawk()
    {
        var theme = ThemeDocument.CreateDefault();
        theme.Targets.DockProvider = "frostdock";
        theme.MenuBar.Enabled = true;
        theme.Targets.UseWindhawkMenuBar = true;

        var resolved = ThemeResolver.Resolve(theme);

        Assert.Equal("frostdock", resolved.DockProviderId);
        Assert.True(resolved.UsesWindhawkMenuBar);
        Assert.Contains("windhawk", resolved.RequiredComponentIds);
        Assert.Contains("frostdock", resolved.RequiredComponentIds);
    }

    [Fact]
    public void WindhawkProvider_IsSingleComponent()
    {
        var theme = ThemeDocument.CreateDefault();
        theme.Targets.DockProvider = "windhawk";
        theme.MenuBar.Enabled = true;

        var resolved = ThemeResolver.Resolve(theme);

        Assert.True(resolved.UsesWindhawkDock);
        Assert.True(resolved.UsesWindhawkMenuBar);
        Assert.Contains("windhawk", resolved.RequiredComponentIds);
        Assert.Contains("Dock 位置", resolved.ComponentHints["windhawk"]);
    }

    [Fact]
    public void DisabledTargets_AreNotRequired()
    {
        var theme = ThemeDocument.CreateDefault();
        theme.Targets.UseAltSnap = false;
        theme.Targets.UseQuickLook = false;

        var resolved = ThemeResolver.Resolve(theme);

        Assert.DoesNotContain("altsnap", resolved.RequiredComponentIds);
        Assert.DoesNotContain("quicklook", resolved.RequiredComponentIds);
    }

    [Fact]
    public void MagnifyIsClamped()
    {
        var theme = ThemeDocument.CreateDefault();
        theme.Dock.Magnify = 2.5;

        var resolved = ThemeResolver.Resolve(theme);

        Assert.Equal(1.8, resolved.EffectiveMagnify, 3);
    }
}
