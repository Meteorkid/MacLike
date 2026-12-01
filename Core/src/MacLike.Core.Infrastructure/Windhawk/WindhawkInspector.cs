using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using MacLike.Core.Application.Abstractions;

namespace MacLike.Core.Infrastructure.Windhawk;

/// <summary>
/// Windhawk 只读探测。没装时所有方法返回空，不抛异常。
/// mods 目录结构：%LOCALAPPDATA%\Windhawk\Mods\&lt;mod-id&gt;\mod.json
/// </summary>
public sealed class WindhawkInspector : IWindhawkInspector
{
    private readonly IRegistryQuery _registry;

    public WindhawkInspector(IRegistryQuery registry)
    {
        _registry = registry ?? throw new ArgumentNullException(nameof(registry));
        DataDirectory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Windhawk");
    }

    public string DataDirectory { get; }

    public bool IsInstalled
    {
        get
        {
            var programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            var programFilesX86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
            var candidates = new[]
            {
                Path.Combine(programFiles, "Windhawk", "windhawk.exe"),
                Path.Combine(programFilesX86, "Windhawk", "windhawk.exe"),
                Path.Combine(DataDirectory, "windhawk.exe"),
            };

            if (candidates.Any(File.Exists))
            {
                return true;
            }

            return _registry.FindDisplayName("Windhawk") is not null;
        }
    }

    public IReadOnlyList<string> GetMods()
    {
        var modsDir = Path.Combine(DataDirectory, "Mods");
        if (!Directory.Exists(modsDir))
        {
            return Array.Empty<string>();
        }

        var mods = new List<string>();
        foreach (var folder in Directory.EnumerateDirectories(modsDir))
        {
            var name = Path.GetFileName(folder);
            var manifest = Path.Combine(folder, "mod.json");
            if (File.Exists(manifest))
            {
                try
                {
                    using var doc = JsonDocument.Parse(File.ReadAllText(manifest));
                    var id = doc.RootElement.TryGetProperty("id", out var prop) ? prop.GetString() : null;
                    if (!string.IsNullOrWhiteSpace(id))
                    {
                        name = id!;
                    }
                }
                catch
                {
                    // 读不了就用目录名。
                }
            }

            mods.Add(name.ToLowerInvariant());
        }

        return mods.Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(m => m, StringComparer.OrdinalIgnoreCase).ToList();
    }
}
