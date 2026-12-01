using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using MacLike.Core.Application.Paths;
using MacLike.Core.Application.Services;
using MacLike.Core.Domain.Components;
using MacLike.Core.Domain.Snapshot;
using MacLike.Core.Domain.Theme;
using MacLike.Core.Tests.Fakes;
using Xunit;

namespace MacLike.Core.Tests;

public sealed class ApplyAndSnapshotTests
{
    [Fact]
    public void BuildPlan_StartsThemeDockAndStopsOthers()
    {
        var theme = ThemeDocument.CreateDefault();
        var states = new[]
        {
            TestData.State("muelle", ComponentGroup.Dock),
            TestData.State("frostdock", ComponentGroup.Dock, running: true, startup: true),
        };

        var service = CreateApplyService();
        var resolved = ThemeResolver.Resolve(theme);
        var plan = service.BuildPlan(resolved, states);

        Assert.Contains(plan.Actions, a => a.Kind == ApplyActionKind.StartProcess && a.ComponentId == "muelle");
        Assert.Contains(plan.Actions, a => a.Kind == ApplyActionKind.StopProcess && a.ComponentId == "frostdock");
        Assert.Contains(plan.Actions, a => a.Kind == ApplyActionKind.DisableStartup && a.ComponentId == "frostdock");
        Assert.Contains(plan.Actions, a => a.Kind == ApplyActionKind.ExportThemePack);
        Assert.True(plan.HasChanges);
    }

    [Fact]
    public void DryRun_DoesNotTouchSystem()
    {
        var theme = ThemeDocument.CreateDefault();
        var states = new[]
        {
            TestData.State("muelle", ComponentGroup.Dock),
            TestData.State("frostdock", ComponentGroup.Dock, running: true, startup: true),
        };

        var (service, process, startup, fileSystem) = CreateApplyServiceWithFakes();
        var plan = service.BuildPlan(ThemeResolver.Resolve(theme), states);
        var result = service.Execute(plan, states, dryRun: true);

        Assert.True(result.DryRun);
        Assert.All(result.Outcomes, o => Assert.True(o.Skipped));
        Assert.Empty(process.Started);
        Assert.Empty(startup.Entries);
        Assert.Empty(fileSystem.Files);
    }

    [Fact]
    public void Execute_StartsStopsAndExports()
    {
        var theme = ThemeDocument.CreateDefault();
        var states = new[]
        {
            TestData.State("muelle", ComponentGroup.Dock),
            TestData.State("frostdock", ComponentGroup.Dock, running: true, startup: true),
        };

        var (service, process, startup, fileSystem) = CreateApplyServiceWithFakes();
        process.Running.Add("frostdock");
        startup.Entries["Frostdock"] = states[1].ResolvedPath;

        var plan = service.BuildPlan(ThemeResolver.Resolve(theme), states);
        var result = service.Execute(plan, states, dryRun: false);

        Assert.True(result.Success);
        Assert.Contains(states[0].ResolvedPath, process.Started);
        Assert.DoesNotContain("Frostdock", startup.Entries.Keys);
        Assert.Contains(fileSystem.Files.Keys, k => k.Contains("apply.md"));
    }

    [Fact]
    public void SnapshotCapturesThemeStartupAndComponents()
    {
        var store = new MemorySnapshotStore();
        var startup = new FakeStartupService();
        startup.Entries["AltSnap"] = @"C:\Apps\AltSnap.exe";
        var service = new SnapshotService(store, startup, new MemoryThemeStore(), new FakeLog());
        var theme = ThemeDocument.CreateDefault();
        theme.Name = "Test Theme";

        var snapshot = service.Capture("manual", theme, TestData.DefaultComponents());

        Assert.Single(store.Items);
        Assert.Equal("Test Theme", snapshot.Theme.Name);
        Assert.Single(snapshot.StartupEntries);
        Assert.Equal(7, snapshot.Components.Count);
        Assert.NotEmpty(snapshot.FileName);
    }

    [Fact]
    public void Restore_RollsBackThemeAndStartup()
    {
        var store = new MemorySnapshotStore();
        var startup = new FakeStartupService();
        var themeStore = new MemoryThemeStore();
        var service = new SnapshotService(store, startup, themeStore, new FakeLog());

        var snapshot = new SnapshotDocument
        {
            Name = "before",
            Theme = ThemeDocument.CreateDefault(),
            Components = new()
            {
                new SnapshotComponentState("muelle", true, true),
            },
        };

        var current = new[]
        {
            new ComponentState
            {
                Descriptor = new ComponentDescriptor
                {
                    Id = "muelle",
                    Name = "Muelle",
                    Group = ComponentGroup.Dock,
                    Startup = true,
                },
                Installed = true,
                StartupEnabled = false,
                ResolvedPath = @"C:\Apps\Muelle\Muelle.exe",
            },
        };
        var result = service.Restore(snapshot, current);

        Assert.True(result.ThemeRestored);
        Assert.Equal(1, result.StartupAdded);
        Assert.Contains("Muelle", startup.Entries.Keys);
        Assert.True(themeStore.Current.Name == snapshot.Theme.Name);
    }

    [Fact]
    public void BuildPlan_RespectsExplicitExportDirectory()
    {
        var theme = ThemeDocument.CreateDefault();
        var states = new[] { TestData.State("muelle", ComponentGroup.Dock) };
        var (service, _, _, fileSystem) = CreateApplyServiceWithFakes();

        var plan = service.BuildPlan(ThemeResolver.Resolve(theme), states, @"mem\custom-exports");
        var result = service.Execute(plan, states, dryRun: false);

        Assert.True(result.Success);
        Assert.Equal(@"mem\custom-exports", plan.ExportDirectory);
        Assert.Contains(fileSystem.Files.Keys, k => k.StartsWith(@"mem\custom-exports", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Exporter_WritesSixFiles()
    {
        var fileSystem = new FakeFileSystem();
        var paths = new AppPaths("mem");
        var exporter = new ThemePackExporter(fileSystem, paths, new FakeLog());
        var theme = ThemeDocument.CreateDefault();
        var resolved = ThemeResolver.Resolve(theme);

        var result = exporter.Export(resolved, TestData.DefaultComponents(), "mem/exports");

        Assert.Equal(6, result.Files.Count);
        Assert.Contains(result.Files, f => f.EndsWith("apply.md"));
        Assert.Contains(result.Files, f => f.EndsWith("theme.json"));
        Assert.Contains(fileSystem.Files.Keys, k => k.EndsWith("pack.json"));
    }

    [Fact]
    public void Exporter_WithIconPackCopiesResourcesAndRecordsManifest()
    {
        var fileSystem = new FakeFileSystem();
        var paths = new AppPaths("mem");
        var exporter = new ThemePackExporter(fileSystem, paths, new FakeLog());
        var theme = ThemeDocument.CreateDefault();
        var resolved = ThemeResolver.Resolve(theme);

        var iconRoot = @"mem\icons\logo";
        var manifestPath = Path.Combine(iconRoot, "manifest.json");
        fileSystem.Directories.Add(iconRoot);
        fileSystem.BinaryFiles[manifestPath] = System.Text.Encoding.UTF8.GetBytes(
            "{\"name\":\"logo\",\"sizes\":[16,32],\"primaryPng\":\"icon-32.png\",\"ico\":\"icon.ico\"}");
        fileSystem.BinaryFiles[Path.Combine(iconRoot, "icon-16.png")] = new byte[] { 1, 2, 3 };
        fileSystem.BinaryFiles[Path.Combine(iconRoot, "icon-32.png")] = new byte[] { 4, 5, 6 };
        fileSystem.BinaryFiles[Path.Combine(iconRoot, "icon.ico")] = new byte[] { 7, 8, 9 };

        var result = exporter.Export(
            resolved,
            TestData.DefaultComponents(),
            "mem/exports",
            new ThemePackIconPack("logo", iconRoot, new[] { 16, 32 }));

        Assert.Equal(6, result.Files.Count);
        Assert.Equal("logo", result.IconPackId);
        Assert.Equal(4, result.IconPackFileCount);
        Assert.Equal(10, result.TotalFileCount);
        Assert.Contains(result.IconPackFiles, f => f.EndsWith(@"icons\logo\manifest.json"));
        Assert.Contains(result.IconPackFiles, f => f.EndsWith(@"icons\logo\icon-16.png"));
        Assert.Contains(result.IconPackFiles, f => f.EndsWith(@"icons\logo\icon.ico"));

        var packPath = fileSystem.Files.Keys.Single(k => k.EndsWith("pack.json"));
        using var document = System.Text.Json.JsonDocument.Parse(fileSystem.Files[packPath]);
        var iconPack = document.RootElement.GetProperty("iconPack");
        Assert.Equal("logo", iconPack.GetProperty("id").GetString());
        Assert.Equal("icons/logo", iconPack.GetProperty("directory").GetString());
        Assert.Equal(4, iconPack.GetProperty("fileCount").GetInt32());
    }

    [Fact]
    public void Exporter_WithInvalidIconPackFailsBeforeWritingPackManifest()
    {
        var fileSystem = new FakeFileSystem();
        var exporter = new ThemePackExporter(fileSystem, new AppPaths("mem"), new FakeLog());
        var resolved = ThemeResolver.Resolve(ThemeDocument.CreateDefault());

        Assert.Throws<DirectoryNotFoundException>(() => exporter.Export(
            resolved,
            TestData.DefaultComponents(),
            "mem/exports",
            new ThemePackIconPack("missing", @"mem\icons\missing", new[] { 16 })));
    }

    [Fact]
    public void ExportZip_WritesArchiveAndRoundTripsWithPackImport()
    {
        var root = Path.Combine(Path.GetTempPath(), "MacLike-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var paths = new AppPaths(Path.Combine(root, "data"));
            var fileSystem = new RealDiskFileSystem();
            var exporter = new ThemePackExporter(fileSystem, paths, new FakeLog());
            var resolved = ThemeResolver.Resolve(ThemeDocument.CreateDefault());
            var result = exporter.ExportZip(
                resolved,
                TestData.DefaultComponents(),
                Path.Combine(root, "exports"));

            Assert.True(File.Exists(result.FilePath));
            Assert.Equal(6, result.EntryCount);
            using (var archive = ZipFile.OpenRead(result.FilePath))
            {
                Assert.Contains(archive.Entries, e => e.FullName == "theme.json");
                Assert.Contains(archive.Entries, e => e.FullName == "pack.json");
                Assert.DoesNotContain(archive.Entries, e => e.FullName.Contains("bin/"));
            }

            var store = new MemoryThemeStore(Path.Combine(root, "data", "theme.json"));
            var importer = new ThemePackImportService(
                fileSystem,
                paths,
                new ThemeImportService(fileSystem, store, new FakeLog()),
                new FakeLog());
            var inspected = importer.Inspect(result.FilePath);

            Assert.True(inspected.Validation.IsValid);
            Assert.Equal(ThemeDocument.CreateDefault().Name, inspected.ThemeImport.Theme?.Name);
            importer.Cleanup(inspected);
        }
        finally
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, recursive: true);
            }
        }
    }

    private static ThemeApplyService CreateApplyService()
        => new(new ThemePackExporter(new FakeFileSystem(), new AppPaths("mem"), new FakeLog()),
            new FakeProcessService(), new FakeStartupService(), new FakeLog());

    private static (ThemeApplyService Service, FakeProcessService Process, FakeStartupService Startup, FakeFileSystem FileSystem)
        CreateApplyServiceWithFakes()
    {
        var fileSystem = new FakeFileSystem();
        var process = new FakeProcessService();
        var startup = new FakeStartupService();
        var exporter = new ThemePackExporter(fileSystem, new AppPaths("mem"), new FakeLog());
        return (new ThemeApplyService(exporter, process, startup, new FakeLog()), process, startup, fileSystem);
    }
}
