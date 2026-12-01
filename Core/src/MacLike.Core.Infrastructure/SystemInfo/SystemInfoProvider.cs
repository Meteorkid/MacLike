using System;
using System.Runtime.InteropServices;
using System.Security.Principal;
using Microsoft.Win32;
using MacLike.Core.Application.Abstractions;
using MacLike.Core.Domain.Host;

namespace MacLike.Core.Infrastructure.SystemInfo;

public sealed class SystemInfoProvider : ISystemInfoProvider
{
    public SystemProfile GetProfile()
    {
        var caption = "Windows";
        var version = string.Empty;
        var build = Environment.OSVersion.Version.Build;

        try
        {
            using var key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion");
            if (key is not null)
            {
                caption = key.GetValue("ProductName") as string ?? caption;
                version = key.GetValue("DisplayVersion") as string ?? string.Empty;
                var buildText = key.GetValue("CurrentBuildNumber") as string;
                if (int.TryParse(buildText, out var parsed))
                {
                    build = parsed;
                }
            }
        }
        catch
        {
            // 注册表读不到就用 Environment 的兜底值。
        }

        // Win11 的注册表 ProductName 仍然写着 "Windows 10"，按 build 纠正。
        if (build >= 22000 && caption.Contains("Windows 10", StringComparison.OrdinalIgnoreCase))
        {
            caption = caption.Replace("Windows 10", "Windows 11", StringComparison.OrdinalIgnoreCase);
        }

        return new SystemProfile
        {
            Caption = caption,
            Version = version,
            BuildNumber = build,
            IsAdmin = IsAdministrator(),
            Architecture = RuntimeInformation.OSArchitecture.ToString(),
            MachineName = Environment.MachineName,
            UserName = Environment.UserName,
            DotNetVersion = Environment.Version.ToString(),
        };
    }

    private static bool IsAdministrator()
    {
        try
        {
            using var identity = WindowsIdentity.GetCurrent();
            var principal = new WindowsPrincipal(identity);
            return principal.IsInRole(WindowsBuiltInRole.Administrator);
        }
        catch
        {
            return false;
        }
    }
}
