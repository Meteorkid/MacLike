using System;
using System.IO;
using System.Text;
using System.Text.Json;
using MacLike.Core.Application.Abstractions;
using MacLike.Core.Domain.Theme;

namespace MacLike.Core.Infrastructure.Storage;

public sealed class JsonThemeStore : IThemeStore
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
    };

    private readonly ILogService _log;

    public JsonThemeStore(string themeFilePath, ILogService log)
    {
        ThemeFilePath = themeFilePath;
        _log = log;
    }

    public string ThemeFilePath { get; }

    public ThemeDocument Load()
    {
        if (!File.Exists(ThemeFilePath))
        {
            var fresh = ThemeDocument.CreateDefault();
            Save(fresh);
            return fresh;
        }

        try
        {
            var json = File.ReadAllText(ThemeFilePath, Encoding.UTF8);
            var doc = JsonSerializer.Deserialize<ThemeDocument>(json, Options);
            if (doc is not null)
            {
                return doc;
            }
        }
        catch (Exception ex)
        {
            _log.Warn("主题文件解析失败，已备份并恢复默认", ex);
        }

        TryBackup();
        var fallback = ThemeDocument.CreateDefault();
        Save(fallback);
        return fallback;
    }

    public void Save(ThemeDocument theme)
    {
        ArgumentNullException.ThrowIfNull(theme);
        var dir = Path.GetDirectoryName(ThemeFilePath);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }

        var tmp = ThemeFilePath + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(theme, Options), new UTF8Encoding(false));
        File.Move(tmp, ThemeFilePath, overwrite: true);
    }

    private void TryBackup()
    {
        try
        {
            if (File.Exists(ThemeFilePath))
            {
                File.Copy(ThemeFilePath, ThemeFilePath + ".bad-" + DateTime.Now.ToString("yyyyMMddHHmmss"), overwrite: true);
            }
        }
        catch
        {
            // 备份失败不影响恢复默认。
        }
    }
}
