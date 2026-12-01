using System;

namespace MacLike.Core.Domain.Host;

/// <summary>一台机器的基础画像，体检报告和冲突规则都会用到。</summary>
public sealed class SystemProfile
{
    public string Caption { get; init; } = "Unknown";

    public string Version { get; init; } = string.Empty;

    public int BuildNumber { get; init; }

    public bool IsWindows11 => BuildNumber >= 22000;

    public bool IsAdmin { get; init; }

    public string Architecture { get; init; } = string.Empty;

    public string MachineName { get; init; } = string.Empty;

    public string UserName { get; init; } = string.Empty;

    public string DotNetVersion { get; init; } = string.Empty;

    public override string ToString()
        => $"{Caption} (build {BuildNumber}) admin={IsAdmin}";

    public static SystemProfile Unknown { get; } = new();
}
