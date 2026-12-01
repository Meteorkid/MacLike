using System;
using System.Linq;
using MacLike.Core.Application.Icons;
using MacLike.Core.Tests.Fakes;
using Xunit;

namespace MacLike.Core.Tests;

public sealed class LiquiDockIconTests
{
    private const string ItemsPath = @"C:\Users\Test\AppData\Local\LiquiDock\items.txt";
    private const string BackupDirectory = @"C:\Users\Test\AppData\Local\MacLike\backups\components\liquidock";
    private const string IconPath = @"C:\Users\Test\AppData\Local\MacLike\icons\firefox\icon-256.png";

    [Fact]
    public void Preview_MatchesLabelAndExecutableName_AndSkipsNonAppBlocks()
    {
        var files = NewFiles();
        var service = NewService(files);

        var preview = service.Preview(new DockIconPack("firefox", "Firefox", IconPath));

        Assert.True(preview.CanApply);
        Assert.Equal(2, preview.Matches.Count);
        Assert.Contains(preview.Matches, m => m.Label == "Firefox" && m.MatchReason == "标签匹配");
        Assert.Contains(preview.Matches, m => m.Label == "Browser" && m.MatchReason == "程序名匹配");
        Assert.DoesNotContain(preview.Matches, m => m.Label == "Recycle Bin");
        Assert.DoesNotContain(preview.Matches, m => m.Label == "Firefox Settings");
        Assert.DoesNotContain(preview.Matches, m => m.Label == "Firefox Plugin");
        Assert.DoesNotContain(preview.Matches, m => m.Label == "Firefox Curated");
    }

    [Fact]
    public void Apply_AddsAndReplacesIcon_WhilePreservingCommentsAndOtherBlocks()
    {
        var files = NewFiles();
        var service = NewService(files);

        var result = service.Apply(new DockIconPack("firefox", "Firefox", IconPath));

        Assert.True(result.Applied);
        Assert.Equal(2, result.ChangedCount);
        Assert.NotNull(result.BackupPath);
        Assert.True(files.FileExists(result.BackupPath!));
        Assert.Contains("# LiquiDock items.", files.Files[result.BackupPath!]);
        Assert.Contains("old-icon.png", files.Files[result.BackupPath!]);

        var text = files.Files[ItemsPath];
        Assert.Contains("# keep this comment", text);
        Assert.Contains("unknown = keep-me", text);
        Assert.Contains("icon    = " + IconPath, text);
        Assert.DoesNotContain("old-icon.png", text);
        Assert.Contains("system  = recycle-bin", text);
        Assert.Contains("icon    = C:\\Icons\\bin.png", text);
        Assert.Contains("kind    = settings", text);
        Assert.Contains("kind    = plugin", text);
        Assert.Contains("icon    = C:\\Icons\\curated.png", text);
        Assert.Contains("icon-credit = Someone", text);

        var preview = service.Preview(new DockIconPack("firefox", "Firefox", IconPath));
        Assert.True(preview.CanApply);
        Assert.All(preview.Matches, m => Assert.Equal(IconPath, m.CurrentIcon));
    }

    [Fact]
    public void Apply_NoMatch_DoesNotWriteOrCreateBackup()
    {
        var files = NewFiles();
        var service = NewService(files);
        var original = files.Files[ItemsPath];

        var result = service.Apply(new DockIconPack("notion", "Notion", IconPath));

        Assert.False(result.Applied);
        Assert.Null(result.BackupPath);
        Assert.Equal(original, files.Files[ItemsPath]);
        Assert.DoesNotContain(files.Files.Keys, k => k.Contains("items.bak-", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Preview_MissingItemsFile_ExplainsHowToCreateIt()
    {
        var files = new FakeFileSystem();
        files.Files[IconPath] = "png";
        var service = NewService(files);

        var preview = service.Preview(new DockIconPack("firefox", "Firefox", IconPath));

        Assert.False(preview.CanApply);
        Assert.False(preview.FileExists);
        Assert.Contains("items.txt", preview.StatusText);
    }

    [Fact]
    public void Apply_MissingIconFile_RefusesWithoutTouchingItems()
    {
        var files = new FakeFileSystem();
        files.Files[ItemsPath] = "[item]\nlabel = Firefox\npath = C:\\Firefox\\firefox.exe\n";
        var service = NewService(files);
        var original = files.Files[ItemsPath];

        var result = service.Apply(new DockIconPack("firefox", "Firefox", IconPath));

        Assert.False(result.Applied);
        Assert.Equal(original, files.Files[ItemsPath]);
    }

    [Fact]
    public void Apply_MultipleMatches_UpdatesAllInOneBackup()
    {
        var files = NewFiles();
        var service = NewService(files);

        var result = service.Apply(new DockIconPack("firefox", "Firefox", IconPath));

        Assert.True(result.Applied);
        Assert.Equal(2, result.ChangedCount);
        Assert.Single(files.Files.Keys, k => k.Contains("items.bak-", StringComparison.OrdinalIgnoreCase));
    }

    private static FakeFileSystem NewFiles()
    {
        var files = new FakeFileSystem();
        files.Files[IconPath] = "png";
        files.Files[ItemsPath] = string.Join("\r\n", new[]
        {
            "# LiquiDock items.",
            "# keep this comment",
            "",
            "[item]",
            "path    = C:\\Program Files\\Firefox\\firefox.exe",
            "label   = Firefox",
            "unknown = keep-me",
            "",
            "[item]",
            "path    = C:\\Browser\\firefox.exe",
            "label   = Browser",
            "icon    = C:\\Icons\\old-icon.png",
            "",
            "[item]",
            "system  = recycle-bin",
            "label   = Recycle Bin",
            "icon    = C:\\Icons\\bin.png",
            "",
            "[item]",
            "kind    = settings",
            "label   = Firefox Settings",
            "",
            "[item]",
            "kind    = plugin",
            "plugin  = firefox",
            "command = open",
            "label   = Firefox Plugin",
            "",
            "[item]",
            "path    = C:\\Firefox\\firefox.exe",
            "label   = Firefox Curated",
            "icon    = C:\\Icons\\curated.png",
            "icon-credit = Someone",
            "",
        });
        return files;
    }

    private static LiquiDockIconService NewService(FakeFileSystem files)
        => new(files, new FakeLog(), ItemsPath, BackupDirectory);
}
