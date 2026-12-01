using System;
using System.Linq;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using MacLike.Core.Application.Abstractions;

namespace MacLike.Core.Infrastructure.Registry;

/// <summary>扫卸载表判断"安装器类"组件是否已装，比只看 exe 路径更稳。</summary>
public sealed class RegistryQuery : IRegistryQuery
{
    private static readonly (RegistryHive Hive, RegistryView View)[] Scopes =
    {
        (RegistryHive.LocalMachine, RegistryView.Registry64),
        (RegistryHive.LocalMachine, RegistryView.Registry32),
        (RegistryHive.CurrentUser, RegistryView.Registry64),
        (RegistryHive.CurrentUser, RegistryView.Registry32),
    };

    public string? FindDisplayName(string pattern)
    {
        if (string.IsNullOrWhiteSpace(pattern))
        {
            return null;
        }

        foreach (var (hive, view) in Scopes)
        {
            try
            {
                using var baseKey = RegistryKey.OpenBaseKey(hive, view);
                using var uninstall = baseKey.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall");
                if (uninstall is null)
                {
                    continue;
                }

                foreach (var subName in uninstall.GetSubKeyNames())
                {
                    using var app = uninstall.OpenSubKey(subName);
                    if (app is null)
                    {
                        continue;
                    }

                    var displayName = app.GetValue("DisplayName") as string;
                    if (!string.IsNullOrWhiteSpace(displayName) && Matches(displayName, pattern))
                    {
                        return displayName;
                    }

                    var icon = app.GetValue("DisplayIcon") as string;
                    if (!string.IsNullOrWhiteSpace(icon) && icon.Contains(pattern.TrimEnd('*'), StringComparison.OrdinalIgnoreCase))
                    {
                        return displayName ?? pattern;
                    }
                }
            }
            catch
            {
                // 某个注册表视图不可读就继续下一个。
            }
        }

        return null;
    }

    private static bool Matches(string value, string pattern)
    {
        pattern = pattern.Trim();
        if (!pattern.Contains('*'))
        {
            return value.Contains(pattern, StringComparison.OrdinalIgnoreCase);
        }

        var regex = "^" + Regex.Escape(pattern).Replace("\\*", ".*") + "$";
        return Regex.IsMatch(value, regex, RegexOptions.IgnoreCase);
    }
}
