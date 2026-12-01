using MacLike.Core.Application.Paths;

namespace MacLike.Core.Tests;

public sealed class AppPathsTests
{
    [Fact]
    public void ExplicitDataRoot_KeepsAllStateUnderIt()
    {
        var root = Path.Combine(Path.GetTempPath(), "maclike-paths-test");
        var paths = new AppPaths(root, @"C:\apps\maclike");

        Assert.Equal(Path.Combine(root, "theme.json"), paths.ThemeFilePath);
        Assert.Equal(Path.Combine(root, "settings.json"), paths.SettingsFilePath);
        Assert.Equal(Path.Combine(root, "icons"), paths.IconsDirectory);
        Assert.Equal(Path.Combine(root, "profiles"), paths.ProfilesDirectory);
        Assert.Equal(Path.Combine(root, "logs"), paths.LogsDirectory);
        Assert.Equal(Path.Combine(root, "updates"), paths.UpdatesDirectory);
        Assert.Equal(@"C:\apps\maclike", paths.PackageRoot);
    }
}
