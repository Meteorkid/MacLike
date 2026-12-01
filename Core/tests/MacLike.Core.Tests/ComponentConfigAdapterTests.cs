using System.Text.Json;
using MacLike.Core.Application.Adapters;
using MacLike.Core.Domain.Theme;
using MacLike.Core.Tests.Fakes;
using Xunit;

namespace MacLike.Core.Tests;

public sealed class ComponentConfigAdapterTests
{
    private const string MuellePath = @"C:\fake\Muelle\config.json";
    private const string MuelleBackups = @"C:\fake\backups\muelle";
    private const string FlowPath = @"C:\fake\FlowLauncher\Settings\Settings.json";
    private const string FlowBackups = @"C:\fake\backups\flow";

    [Fact]
    public void MuellePreview_MapsThemeAndPreservesUnknownKeysOnApply()
    {
        var files = new FakeFileSystem();
        files.WriteAllText(MuellePath, """
            {
              "pinned": ["terminal"],
              "iconSize": 32,
              "appearance": "auto",
              "autoHide": false,
              "smartHide": true,
              "genie": false,
              "menuBar": false
            }
            """);
        var adapter = new MuelleConfigAdapter(files, new FakeLog(), MuellePath, MuelleBackups);
        var theme = CreateTheme();

        var preview = adapter.Preview(theme, installed: true, running: false);
        Assert.True(preview.CanApply);
        Assert.Contains(preview.Changes, c => c.Key == "iconSize" && c.Changed);
        Assert.Contains(preview.Changes, c => c.Key == "smartHide" && c.Changed);

        var result = adapter.Apply(theme, installed: true, running: false);
        Assert.True(result.Applied);
        Assert.True(result.ChangedCount > 0);
        Assert.True(files.FileExists(result.BackupPath!));

        using var document = JsonDocument.Parse(files.ReadAllText(MuellePath));
        var root = document.RootElement;
        Assert.Equal(48, root.GetProperty("iconSize").GetInt32());
        Assert.False(root.GetProperty("smartHide").GetBoolean());
        Assert.False(root.GetProperty("autoHide").GetBoolean());
        Assert.Equal("terminal", root.GetProperty("pinned")[0].GetString());
    }

    [Fact]
    public void MuelleBackup_CanRestoreAndKeepsPreRestoreCopy()
    {
        var files = new FakeFileSystem();
        var original = """{"iconSize":32,"appearance":"auto"}""";
        files.WriteAllText(MuellePath, original);
        var adapter = new MuelleConfigAdapter(files, new FakeLog(), MuellePath, MuelleBackups);
        var applied = adapter.Apply(CreateTheme(), installed: true, running: false);

        Assert.True(applied.Applied);
        Assert.Contains(applied.BackupPath, adapter.ListBackups());

        var restored = adapter.Restore(applied.BackupPath!, running: false);

        Assert.True(restored.Applied);
        Assert.Equal(original, files.ReadAllText(MuellePath));
        Assert.NotNull(restored.BackupPath);
        Assert.Contains("before-restore", Path.GetFileName(restored.BackupPath!));
        Assert.True(files.FileExists(restored.BackupPath!));
    }

    [Fact]
    public void Apply_WhenComponentRunning_IsBlockedWithoutWritingOrBackup()
    {
        var files = new FakeFileSystem();
        var original = """{"iconSize":32}""";
        files.WriteAllText(MuellePath, original);
        var adapter = new MuelleConfigAdapter(files, new FakeLog(), MuellePath, MuelleBackups);
        var theme = CreateTheme();

        var preview = adapter.Preview(theme, installed: true, running: true);
        var result = adapter.Apply(theme, installed: true, running: true);

        Assert.False(preview.CanApply);
        Assert.Equal(ComponentConfigState.ComponentRunning, preview.State);
        Assert.False(result.Applied);
        Assert.Equal(original, files.ReadAllText(MuellePath));
        Assert.DoesNotContain(files.Files.Keys, key => key.Contains("backups", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Preview_FileMissing_IsClearAndNotApplyable()
    {
        var files = new FakeFileSystem();
        var adapter = new MuelleConfigAdapter(files, new FakeLog(), MuellePath, MuelleBackups);
        var preview = adapter.Preview(CreateTheme(), installed: true, running: false);

        Assert.Equal(ComponentConfigState.FileMissing, preview.State);
        Assert.False(preview.CanApply);
        Assert.Empty(preview.Changes);
    }

    [Fact]
    public void Preview_InvalidJson_IsBlocked()
    {
        var files = new FakeFileSystem();
        files.WriteAllText(MuellePath, "{ not json");
        var adapter = new MuelleConfigAdapter(files, new FakeLog(), MuellePath, MuelleBackups);

        var preview = adapter.Preview(CreateTheme(), installed: true, running: false);

        Assert.Equal(ComponentConfigState.InvalidJson, preview.State);
        Assert.False(preview.CanApply);
    }

    [Fact]
    public void FlowPreview_WritesKnownFieldsAndPreservesThemeAndUnknownKeys()
    {
        var files = new FakeFileSystem();
        files.WriteAllText(FlowPath, """
            {
              "Theme": "System",
              "UseDropShadowEffect": false,
              "BackdropType": 0,
              "UseAnimation": false,
              "AnimationSpeed": "Slow",
              "CustomAnimationLength": 500,
              "Unknown": { "keep": true }
            }
            """);
        var adapter = new FlowLauncherConfigAdapter(files, new FakeLog(), FlowPath, FlowBackups);
        var theme = CreateTheme();

        var preview = adapter.Preview(theme, installed: true, running: false);
        Assert.True(preview.CanApply);
        Assert.Contains(preview.Changes, c => c.Key == "BackdropType" && c.Changed);

        var result = adapter.Apply(theme, installed: true, running: false);
        Assert.True(result.Applied);

        using var document = JsonDocument.Parse(files.ReadAllText(FlowPath));
        var root = document.RootElement;
        Assert.Equal("System", root.GetProperty("Theme").GetString());
        Assert.Equal(1, root.GetProperty("BackdropType").GetInt32());
        Assert.True(root.GetProperty("UseDropShadowEffect").GetBoolean());
        Assert.True(root.GetProperty("UseAnimation").GetBoolean());
        Assert.Equal("Custom", root.GetProperty("AnimationSpeed").GetString());
        Assert.Equal(320, root.GetProperty("CustomAnimationLength").GetInt32());
        Assert.True(root.GetProperty("Unknown").GetProperty("keep").GetBoolean());
    }

    private static ThemeDocument CreateTheme()
    {
        var theme = ThemeDocument.CreateDefault();
        theme.Dock.IconSize = 48;
        theme.Dock.AutoHide = false;
        theme.Dock.Magnify = 1.35;
        theme.Motion.Minimize = "genie";
        theme.Motion.DurationMs = 320;
        theme.Appearance.Blur = "acrylic";
        return theme;
    }
}
