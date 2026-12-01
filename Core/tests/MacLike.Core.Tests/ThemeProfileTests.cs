using System.Text.Json;
using MacLike.Core.Application.Services;
using MacLike.Core.Domain.Theme;
using MacLike.Core.Tests.Fakes;
using Xunit;

namespace MacLike.Core.Tests;

public sealed class ThemeProfileTests
{
    private const string ProfileDirectory = @"C:\fake\profiles";

    [Fact]
    public void Save_List_Inspect_Apply_WorksAndBacksUpCurrentTheme()
    {
        var files = new FakeFileSystem();
        var store = new MemoryThemeStore();
        files.WriteAllText(store.ThemeFilePath, Serialize(store.Current));
        var service = CreateService(files, store);
        var theme = CreateTheme("工作");

        var saved = service.Save("工作", theme);
        Assert.True(saved.Saved);
        Assert.True(files.FileExists(saved.FilePath));

        var list = service.List();
        Assert.Single(list);
        Assert.Equal("工作", list[0].Name);
        Assert.True(list[0].Valid);

        var inspected = service.Inspect("工作");
        Assert.True(inspected.Validation.IsValid);
        Assert.Equal("工作", inspected.Theme?.Name);

        var applied = service.Apply(inspected);
        Assert.True(applied.Applied);
        Assert.Equal("工作", store.Current.Name);
        Assert.Equal("#0A84FF", store.Current.Appearance.Accent);
        Assert.NotNull(applied.BackupPath);
        Assert.True(files.FileExists(applied.BackupPath!));
        Assert.Contains(".bak-", applied.BackupPath);
    }

    [Fact]
    public void Save_SameName_RequiresOverwriteAndReplacesContent()
    {
        var files = new FakeFileSystem();
        var store = new MemoryThemeStore();
        var service = CreateService(files, store);
        var first = service.Save("工作", CreateTheme("工作"));
        Assert.True(first.Saved);

        var second = service.Save("工作", CreateTheme("工作", "#FF0000"));
        Assert.False(second.Saved);

        var replaced = service.Save("工作", CreateTheme("工作", "#FF0000"), overwrite: true);
        Assert.True(replaced.Saved);
        Assert.Equal("#FF0000", service.Inspect("工作").Theme?.Appearance.Accent);
    }

    [Fact]
    public void Save_InvalidTheme_IsRejected()
    {
        var files = new FakeFileSystem();
        var store = new MemoryThemeStore();
        var service = CreateService(files, store);
        var invalid = CreateTheme("坏档案");
        invalid.Appearance.Accent = "red";

        var result = service.Save("坏档案", invalid);

        Assert.False(result.Saved);
        Assert.Contains("校验", result.Message);
        Assert.Empty(service.List());
    }

    [Fact]
    public void Inspect_InvalidJson_IsBlockedAndDoesNotChangeTheme()
    {
        var files = new FakeFileSystem();
        var store = new MemoryThemeStore();
        files.WriteAllText(@"C:\fake\profiles\坏档案.json", "{ bad json");
        var service = CreateService(files, store);

        var inspected = service.Inspect("坏档案");
        var applied = service.Apply(inspected);

        Assert.False(inspected.Validation.IsValid);
        Assert.False(applied.Applied);
        Assert.Equal("MacLike Default", store.Current.Name);
    }

    [Fact]
    public void Delete_RemovesOnlyTheNamedProfile()
    {
        var files = new FakeFileSystem();
        var store = new MemoryThemeStore();
        var service = CreateService(files, store);
        service.Save("工作", CreateTheme("工作"));
        service.Save("娱乐", CreateTheme("娱乐", "#FF0000"));

        Assert.True(service.Delete("工作"));
        Assert.Single(service.List());
        Assert.Equal("娱乐", service.List()[0].Name);
        Assert.False(service.Delete("不存在"));
    }

    private static ThemeProfileService CreateService(FakeFileSystem files, MemoryThemeStore store)
        => new(files, store, new FakeLog(), ProfileDirectory);

    private static ThemeDocument CreateTheme(string name, string accent = "#0A84FF")
    {
        var theme = ThemeDocument.CreateDefault();
        theme.Name = name;
        theme.Appearance.Accent = accent;
        theme.Dock.IconSize = 48;
        theme.Dock.Height = 64;
        return theme;
    }

    private static string Serialize(ThemeDocument theme)
        => JsonSerializer.Serialize(theme, new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        });
}
