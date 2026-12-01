using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using MacLike.Core.Application.Abstractions;
using MacLike.Core.Domain.Components;

namespace MacLike.Core.Infrastructure.Storage;

/// <summary>
/// manifest.json → ComponentCatalog。
/// 地址、大小、许可证都在 manifest 里，Core 不复制一份，避免两头打架。
/// </summary>
public sealed class ManifestCatalogProvider : IComponentCatalogProvider
{
    private readonly string _manifestPath;
    private readonly ILogService _log;

    public ManifestCatalogProvider(string packageRoot, ILogService log)
    {
        _manifestPath = Path.Combine(packageRoot, "manifest.json");
        _log = log;
    }

    public string ManifestPath => _manifestPath;

    public ComponentCatalog Load()
    {
        if (!File.Exists(_manifestPath))
        {
            _log.Warn($"找不到组件清单：{_manifestPath}");
            return ComponentCatalog.Empty;
        }

        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(_manifestPath));
            if (!doc.RootElement.TryGetProperty("components", out var array) || array.ValueKind != JsonValueKind.Array)
            {
                return ComponentCatalog.Empty;
            }

            var list = new List<ComponentDescriptor>();
            foreach (var element in array.EnumerateArray())
            {
                var id = GetString(element, "id");
                if (string.IsNullOrWhiteSpace(id))
                {
                    continue;
                }

                list.Add(new ComponentDescriptor
                {
                    Id = id!,
                    Name = GetString(element, "name") ?? id!,
                    Group = ComponentDescriptor.ParseGroup(GetString(element, "group")),
                    Kind = GetString(element, "kind") ?? "installer",
                    Exe = GetString(element, "exe") ?? string.Empty,
                    Dir = GetString(element, "dir") ?? string.Empty,
                    Proc = GetString(element, "proc") ?? string.Empty,
                    Display = GetString(element, "display") ?? string.Empty,
                    Startup = GetBool(element, "startup"),
                    NeedsAdmin = GetBool(element, "needs_admin"),
                    License = GetString(element, "license") ?? string.Empty,
                    Repo = GetString(element, "repo") ?? string.Empty,
                    Description = GetString(element, "desc") ?? string.Empty,
                    SizeMb = GetDouble(element, "size_mb"),
                    InstallAction = ComponentDescriptor.ResolveInstallAction(id!),
                });
            }

            _log.Info($"组件清单加载完成：{list.Count} 个");
            return new ComponentCatalog(list);
        }
        catch (Exception ex)
        {
            _log.Error("组件清单解析失败", ex);
            return ComponentCatalog.Empty;
        }
    }

    private static string? GetString(JsonElement element, string name)
        => element.TryGetProperty(name, out var prop) && prop.ValueKind == JsonValueKind.String
            ? prop.GetString()
            : null;

    private static bool GetBool(JsonElement element, string name)
        => element.TryGetProperty(name, out var prop) && prop.ValueKind == JsonValueKind.True;

    private static double GetDouble(JsonElement element, string name)
        => element.TryGetProperty(name, out var prop) && prop.ValueKind == JsonValueKind.Number && prop.TryGetDouble(out var value)
            ? value
            : 0d;
}
