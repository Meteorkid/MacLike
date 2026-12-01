using System;
using System.IO;
using System.Text;
using System.Text.Json;
using MacLike.Core.Application.Abstractions;
using MacLike.Core.Application.Settings;

namespace MacLike.Core.Infrastructure.Storage;

public sealed class JsonSettingsStore : ISettingsStore
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
    };

    private readonly ILogService _log;

    public JsonSettingsStore(string settingsFilePath, ILogService log)
    {
        SettingsFilePath = settingsFilePath;
        _log = log;
    }

    public string SettingsFilePath { get; }

    public CoreSettings Load()
    {
        if (!File.Exists(SettingsFilePath))
        {
            var fresh = new CoreSettings();
            Save(fresh);
            return fresh;
        }

        try
        {
            var json = File.ReadAllText(SettingsFilePath, Encoding.UTF8);
            return JsonSerializer.Deserialize<CoreSettings>(json, Options) ?? new CoreSettings();
        }
        catch (Exception ex)
        {
            _log.Warn("设置文件解析失败，使用默认值", ex);
            return new CoreSettings();
        }
    }

    public void Save(CoreSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var dir = Path.GetDirectoryName(SettingsFilePath);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }

        var tmp = SettingsFilePath + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(settings, Options), new UTF8Encoding(false));
        File.Move(tmp, SettingsFilePath, overwrite: true);
    }
}
