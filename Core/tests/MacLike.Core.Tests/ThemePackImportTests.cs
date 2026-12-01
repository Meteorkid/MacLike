using System.IO.Compression;
using System.Text.Json;
using MacLike.Core.Application.Abstractions;
using MacLike.Core.Application.Paths;
using MacLike.Core.Application.Services;
using MacLike.Core.Domain.Theme;
using MacLike.Core.Tests.Fakes;
using Xunit;

namespace MacLike.Core.Tests;

public sealed class ThemePackImportTests
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    [Fact]
    public void Inspect_ValidPack_ReadsThemeAndIconWithoutWriting()
    {
        var (fileSystem, store, service, packDirectory) = CreatePack("Pack Theme", includeIcon: true);

        var result = service.Inspect(packDirectory);

        Assert.True(result.Validation.IsValid);
        Assert.Equal("Pack Theme", result.ThemeImport.Theme?.Name);
        Assert.Equal("logo", result.SourceIconPackId);
        Assert.Equal("logo", result.IconPackId);
        Assert.Equal(3, result.IconPackFileCount);
        Assert.False(result.Imported);
        Assert.Equal("MacLike Default", store.Current.Name);
        Assert.False(fileSystem.DirectoryExists(Path.Combine("mem", "icons", "logo")));
    }

    [Fact]
    public void Apply_ValidPack_ImportsThemeAndInstallsIconResources()
    {
        var (fileSystem, store, service, packDirectory) = CreatePack("Pack Theme", includeIcon: true);

        var result = service.Apply(service.Inspect(packDirectory));

        Assert.True(result.ThemeImported);
        Assert.True(result.Imported);
        Assert.Equal("Pack Theme", store.Current.Name);
        Assert.NotNull(result.ThemeImport.BackupPath);
        Assert.Equal("logo", result.IconPackId);
        Assert.True(fileSystem.DirectoryExists(result.IconPackDirectory!));
        Assert.True(fileSystem.FileExists(Path.Combine(result.IconPackDirectory!, "manifest.json")));
        Assert.True(fileSystem.FileExists(Path.Combine(result.IconPackDirectory!, "icon-16.png")));
        Assert.True(fileSystem.FileExists(Path.Combine(result.IconPackDirectory!, "icon.ico")));
    }

    [Fact]
    public void Apply_SecondPackWithSameIcon_UsesSuffixAndDoesNotOverwrite()
    {
        var (_, _, service, packDirectory) = CreatePack("Pack Theme", includeIcon: true);
        var first = service.Apply(service.Inspect(packDirectory));
        Assert.True(first.Imported);

        var second = service.Apply(service.Inspect(packDirectory));

        Assert.True(second.Imported);
        Assert.Equal("logo-2", second.IconPackId);
        Assert.NotEqual(first.IconPackDirectory, second.IconPackDirectory);
    }

    [Fact]
    public void Inspect_MalformedPackManifest_IsRejectedWithoutChangingTheme()
    {
        var (fileSystem, store, service, packDirectory) = CreatePack("Pack Theme", includeIcon: false);
        fileSystem.WriteAllText(Path.Combine(packDirectory, "pack.json"), "{ broken");

        var result = service.Inspect(packDirectory);
        var applied = service.Apply(result);

        Assert.False(result.Validation.IsValid);
        Assert.Contains(result.Validation.Issues, i => i.Code == "PACK_MANIFEST_JSON");
        Assert.False(applied.ThemeImported);
        Assert.Equal("MacLike Default", store.Current.Name);
    }

    [Fact]
    public void Inspect_ZipValidPack_ExtractsToStagingAndDoesNotWriteTheme()
    {
        using var context = CreateZipPack("Zip Theme", includeIcon: true);

        var result = context.Service.Inspect(context.ZipPath);

        Assert.True(result.Validation.IsValid);
        Assert.True(result.IsArchive);
        Assert.NotNull(result.StagingDirectory);
        Assert.True(Directory.Exists(result.StagingDirectory));
        Assert.True(File.Exists(Path.Combine(result.StagingDirectory!, "theme.json")));
        Assert.Equal("Zip Theme", result.ThemeImport.Theme?.Name);
        Assert.Equal("logo", result.SourceIconPackId);
        Assert.Equal("MacLike Default", context.Store.Current.Name);

        context.Service.Cleanup(result);
        Assert.False(Directory.Exists(result.StagingDirectory));
    }

    [Fact]
    public void Apply_ZipValidPack_ImportsThemeAndInstallsIconThenCleansStaging()
    {
        using var context = CreateZipPack("Zip Theme", includeIcon: true);

        var result = context.Service.Apply(context.Service.Inspect(context.ZipPath));

        Assert.True(result.ThemeImported);
        Assert.True(result.Imported);
        Assert.Equal("Zip Theme", context.Store.Current.Name);
        Assert.NotNull(result.ThemeImport.BackupPath);
        Assert.True(File.Exists(result.ThemeImport.BackupPath));
        Assert.Equal("logo", result.IconPackId);
        Assert.True(Directory.Exists(result.IconPackDirectory!));
        Assert.True(File.Exists(Path.Combine(result.IconPackDirectory!, "manifest.json")));
        Assert.True(File.Exists(Path.Combine(result.IconPackDirectory!, "icon-16.png")));
        Assert.False(Directory.Exists(result.StagingDirectory));
    }

    [Fact]
    public void Inspect_ZipWithTraversalEntry_IsRejectedWithoutWritingOutsideStaging()
    {
        var root = Path.Combine(Path.GetTempPath(), "MacLike-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var zipPath = Path.Combine(root, "evil.zip");
            using (var archive = ZipFile.Open(zipPath, ZipArchiveMode.Create))
            {
                var theme = ThemeDocument.CreateDefault();
                theme.Name = "Evil Theme";
                var themeEntry = archive.CreateEntry("theme.json");
                using (var writer = new StreamWriter(themeEntry.Open()))
                {
                    writer.Write(JsonSerializer.Serialize(theme, JsonOptions));
                }

                var evil = archive.CreateEntry("../outside.txt");
                using (var writer = new StreamWriter(evil.Open()))
                {
                    writer.Write("escaped");
                }
            }

            var fileSystem = new DiskFileSystem();
            var store = new MemoryThemeStore(Path.Combine(root, "data", "theme.json"));
            var service = new ThemePackImportService(
                fileSystem,
                new AppPaths(Path.Combine(root, "data")),
                new ThemeImportService(fileSystem, store, new FakeLog()),
                new FakeLog());

            var result = service.Inspect(zipPath);

            Assert.False(result.Validation.IsValid);
            Assert.Contains(result.Validation.Issues, i => i.Code == "PACK_ZIP_ENTRY");
            Assert.False(File.Exists(Path.Combine(root, "outside.txt")));
        }
        finally
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, recursive: true);
            }
        }
    }

    [Fact]
    public void Inspect_ZipWithSingleTopLevelFolder_ImportsFromThatFolder()
    {
        using var context = CreateZipPack("Folder Theme", includeIcon: true, includeBaseDirectory: true);

        var result = context.Service.Inspect(context.ZipPath);
        Assert.True(result.Validation.IsValid);
        Assert.True(result.IsArchive);
        Assert.Equal("Folder Theme", result.ThemeImport.Theme?.Name);
        Assert.NotEqual(result.StagingDirectory, result.PackDirectory);
        Assert.True(File.Exists(Path.Combine(result.PackDirectory, "theme.json")));

        var applied = context.Service.Apply(result);
        Assert.True(applied.Imported);
        Assert.Equal("Folder Theme", context.Store.Current.Name);
        Assert.False(Directory.Exists(applied.StagingDirectory));
    }

    [Fact]
    public void Inspect_ZipWithDuplicateEntry_IsRejected()
    {
        var root = Path.Combine(Path.GetTempPath(), "MacLike-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var zipPath = Path.Combine(root, "duplicate.zip");
            using (var archive = ZipFile.Open(zipPath, ZipArchiveMode.Create))
            {
                var theme = ThemeDocument.CreateDefault();
                theme.Name = "Duplicate Theme";
                using (var first = new StreamWriter(archive.CreateEntry("theme.json").Open()))
                {
                    first.Write(JsonSerializer.Serialize(theme, JsonOptions));
                }

                using (var second = new StreamWriter(archive.CreateEntry("theme.json").Open()))
                {
                    second.Write(JsonSerializer.Serialize(theme, JsonOptions));
                }
            }

            var fileSystem = new DiskFileSystem();
            var store = new MemoryThemeStore(Path.Combine(root, "data", "theme.json"));
            var service = new ThemePackImportService(
                fileSystem,
                new AppPaths(Path.Combine(root, "data")),
                new ThemeImportService(fileSystem, store, new FakeLog()),
                new FakeLog());

            var result = service.Inspect(zipPath);

            Assert.False(result.Validation.IsValid);
            Assert.Contains(result.Validation.Issues, i => i.Code == "PACK_ZIP_ENTRY");
        }
        finally
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, recursive: true);
            }
        }
    }

    private static ZipPackContext CreateZipPack(string themeName, bool includeIcon, bool includeBaseDirectory = false)
    {
        var root = Path.Combine(Path.GetTempPath(), "MacLike-tests", Guid.NewGuid().ToString("N"));
        var pack = Path.Combine(root, "pack");
        Directory.CreateDirectory(pack);

        var dataRoot = Path.Combine(root, "data");
        Directory.CreateDirectory(dataRoot);
        var themeFile = Path.Combine(dataRoot, "theme.json");
        var initial = ThemeDocument.CreateDefault();
        File.WriteAllText(themeFile, JsonSerializer.Serialize(initial, JsonOptions));

        var store = new MemoryThemeStore(themeFile);
        var fileSystem = new DiskFileSystem();
        var themeImport = new ThemeImportService(fileSystem, store, new FakeLog());
        var service = new ThemePackImportService(fileSystem, new AppPaths(dataRoot), themeImport, new FakeLog());

        var theme = ThemeDocument.CreateDefault();
        theme.Name = themeName;
        File.WriteAllText(Path.Combine(pack, "theme.json"), JsonSerializer.Serialize(theme, JsonOptions));

        var packJson = includeIcon
            ? "{\"schema\":1,\"iconPack\":{\"id\":\"logo\",\"directory\":\"icons/logo\",\"sizes\":[16],\"fileCount\":3}}"
            : "{\"schema\":1,\"iconPack\":null}";
        File.WriteAllText(Path.Combine(pack, "pack.json"), packJson);

        if (includeIcon)
        {
            var iconDirectory = Path.Combine(pack, "icons", "logo");
            Directory.CreateDirectory(iconDirectory);
            File.WriteAllBytes(Path.Combine(iconDirectory, "manifest.json"), new byte[] { 1 });
            File.WriteAllBytes(Path.Combine(iconDirectory, "icon-16.png"), new byte[] { 2 });
            File.WriteAllBytes(Path.Combine(iconDirectory, "icon.ico"), new byte[] { 3 });
        }

        var zipPath = Path.Combine(root, "pack.zip");
        ZipFile.CreateFromDirectory(pack, zipPath, CompressionLevel.Optimal, includeBaseDirectory);
        return new ZipPackContext(root, zipPath, store, service);
    }

    private sealed class ZipPackContext : IDisposable
    {
        public ZipPackContext(string root, string zipPath, MemoryThemeStore store, ThemePackImportService service)
        {
            Root = root;
            ZipPath = zipPath;
            Store = store;
            Service = service;
        }

        public string Root { get; }

        public string ZipPath { get; }

        public MemoryThemeStore Store { get; }

        public ThemePackImportService Service { get; }

        public void Dispose()
        {
            try
            {
                if (Directory.Exists(Root))
                {
                    Directory.Delete(Root, recursive: true);
                }
            }
            catch
            {
                // 测试清理失败不影响断言。
            }
        }
    }

    private sealed class DiskFileSystem : IFileSystem
    {
        public string ExpandPath(string path) => path;

        public bool FileExists(string path) => File.Exists(path);

        public bool DirectoryExists(string path) => Directory.Exists(path);

        public string ReadAllText(string path) => File.ReadAllText(path);

        public void WriteAllText(string path, string content)
        {
            var parent = Path.GetDirectoryName(path);
            if (parent is not null)
            {
                Directory.CreateDirectory(parent);
            }

            File.WriteAllText(path, content);
        }

        public byte[] ReadAllBytes(string path) => File.ReadAllBytes(path);

        public void WriteAllBytes(string path, byte[] content)
        {
            var parent = Path.GetDirectoryName(path);
            if (parent is not null)
            {
                Directory.CreateDirectory(parent);
            }

            File.WriteAllBytes(path, content);
        }

        public void EnsureDirectory(string path) => Directory.CreateDirectory(path);

        public IReadOnlyList<string> EnumerateFiles(string directory, string pattern, bool recursive = false)
            => Directory.Exists(directory)
                ? Directory.EnumerateFiles(directory, pattern, recursive ? SearchOption.AllDirectories : SearchOption.TopDirectoryOnly)
                    .OrderBy(f => f, StringComparer.OrdinalIgnoreCase)
                    .ToList()
                : Array.Empty<string>();

        public void DeleteFile(string path)
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
    }

    private static (FakeFileSystem FileSystem, MemoryThemeStore Store, ThemePackImportService Service, string PackDirectory)
        CreatePack(string themeName, bool includeIcon)
    {
        var fileSystem = new FakeFileSystem();
        var store = new MemoryThemeStore();
        fileSystem.WriteAllText(store.ThemeFilePath, JsonSerializer.Serialize(store.Current, JsonOptions));

        var packDirectory = @"mem\packs\demo";
        fileSystem.Directories.Add(packDirectory);

        var theme = ThemeDocument.CreateDefault();
        theme.Name = themeName;
        fileSystem.WriteAllText(Path.Combine(packDirectory, "theme.json"), JsonSerializer.Serialize(theme, JsonOptions));

        var packJson = includeIcon
            ? "{\"schema\":1,\"iconPack\":{\"id\":\"logo\",\"directory\":\"icons/logo\",\"sizes\":[16],\"fileCount\":3}}"
            : "{\"schema\":1,\"iconPack\":null}";
        fileSystem.WriteAllText(Path.Combine(packDirectory, "pack.json"), packJson);

        if (includeIcon)
        {
            var iconDirectory = Path.Combine(packDirectory, "icons", "logo");
            fileSystem.Directories.Add(iconDirectory);
            fileSystem.BinaryFiles[Path.Combine(iconDirectory, "manifest.json")] = new byte[] { 1 };
            fileSystem.BinaryFiles[Path.Combine(iconDirectory, "icon-16.png")] = new byte[] { 2 };
            fileSystem.BinaryFiles[Path.Combine(iconDirectory, "icon.ico")] = new byte[] { 3 };
        }

        var themeImport = new ThemeImportService(fileSystem, store, new FakeLog());
        var service = new ThemePackImportService(fileSystem, new AppPaths("mem"), themeImport, new FakeLog());
        return (fileSystem, store, service, packDirectory);
    }
}
