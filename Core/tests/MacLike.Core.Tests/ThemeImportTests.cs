using System.Text.Json;
using MacLike.Core.Application.Services;
using MacLike.Core.Domain.Theme;
using MacLike.Core.Tests.Fakes;
using Xunit;

namespace MacLike.Core.Tests;

public sealed class ThemeImportTests
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    [Fact]
    public void Inspect_ValidTheme_DoesNotWrite()
    {
        var (fileSystem, store, service, importPath) = CreateService("Imported Theme");

        var result = service.Inspect(importPath);

        Assert.True(result.Validation.IsValid);
        Assert.False(result.Imported);
        Assert.NotNull(result.Theme);
        Assert.Equal("Imported Theme", result.Theme!.Name);
        Assert.Equal("MacLike Default", store.Current.Name);
        Assert.DoesNotContain(fileSystem.Files.Keys, k => k.Contains(".bak-"));
    }

    [Fact]
    public void Apply_ValidTheme_BacksUpAndSaves()
    {
        var (fileSystem, store, service, importPath) = CreateService("Imported Theme");
        var inspected = service.Inspect(importPath);

        var applied = service.Apply(inspected);

        Assert.True(applied.Imported);
        Assert.NotNull(applied.BackupPath);
        Assert.True(fileSystem.FileExists(applied.BackupPath!));
        Assert.Equal("Imported Theme", store.Current.Name);
    }

    [Fact]
    public void Inspect_InvalidAccent_IsRejectedAndDoesNotOverwrite()
    {
        var (_, store, service, importPath) = CreateService("Broken Theme", accent: "red");

        var inspected = service.Inspect(importPath);
        var applied = service.Apply(inspected);

        Assert.False(inspected.Validation.IsValid);
        Assert.Contains(inspected.Validation.Issues, i => i.Code == "THEME_ACCENT");
        Assert.False(applied.Imported);
        Assert.Equal("MacLike Default", store.Current.Name);
    }

    [Fact]
    public void Inspect_MalformedJson_ReturnsReadableError()
    {
        var fileSystem = new FakeFileSystem();
        var store = new MemoryThemeStore();
        var service = new ThemeImportService(fileSystem, store, new FakeLog());
        fileSystem.WriteAllText("mem://bad.json", "{ broken");

        var result = service.Inspect("mem://bad.json");

        Assert.False(result.Validation.IsValid);
        Assert.Contains(result.Validation.Issues, i => i.Code == "THEME_IMPORT_JSON");
        Assert.Null(result.Theme);
    }

    private static (FakeFileSystem FileSystem, MemoryThemeStore Store, ThemeImportService Service, string ImportPath)
        CreateService(string importedName, string accent = "#0A84FF")
    {
        var fileSystem = new FakeFileSystem();
        var store = new MemoryThemeStore();
        fileSystem.WriteAllText(store.ThemeFilePath, JsonSerializer.Serialize(store.Current, JsonOptions));

        var imported = ThemeDocument.CreateDefault();
        imported.Name = importedName;
        imported.Appearance.Accent = accent;
        var importPath = "mem://import-theme.json";
        fileSystem.WriteAllText(importPath, JsonSerializer.Serialize(imported, JsonOptions));

        return (fileSystem, store, new ThemeImportService(fileSystem, store, new FakeLog()), importPath);
    }
}
