using System;
using System.IO;

namespace MacLike.Core.Infrastructure.Composition;

/// <summary>
/// 定位 MacLike 工具包根目录（含 manifest.json 的那一层）。
/// 开发时从 bin 一路向上找，发布后 Core 也放在包内，逻辑一致。
/// </summary>
public static class PackageLocator
{
    public static string? Find(string? hint = null, int maxLevels = 12)
    {
        if (!string.IsNullOrWhiteSpace(hint) && HasManifest(hint!))
        {
            return Path.GetFullPath(hint!);
        }

        var dir = AppContext.BaseDirectory;
        for (var i = 0; i < maxLevels && !string.IsNullOrEmpty(dir); i++)
        {
            if (HasManifest(dir))
            {
                return Path.GetFullPath(dir);
            }

            var parent = Path.GetDirectoryName(dir.TrimEnd(Path.DirectorySeparatorChar));
            if (parent is null || parent == dir)
            {
                break;
            }

            dir = parent;
        }

        return null;
    }

    private static bool HasManifest(string dir)
        => File.Exists(Path.Combine(dir, "manifest.json"));
}
