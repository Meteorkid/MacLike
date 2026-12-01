using MacLike.Core.Domain.Components;
using MacLike.Core.Domain.Host;

namespace MacLike.Core.Tests.Fakes;

internal static class TestData
{
    public static ComponentDescriptor Descriptor(string id, ComponentGroup group, bool startup = false, string? proc = null)
        => new()
        {
            Id = id,
            Name = char.ToUpperInvariant(id[0]) + id[1..],
            Group = group,
            Startup = startup,
            Proc = proc ?? id,
        };

    public static ComponentState State(
        string id,
        ComponentGroup group,
        bool installed = true,
        bool running = false,
        bool startup = false,
        string? path = null,
        string? proc = null)
        => new()
        {
            Descriptor = Descriptor(id, group, startup, proc),
            Installed = installed,
            Running = running,
            StartupEnabled = startup,
            ResolvedPath = path ?? $@"C:\Apps\{id}\{id}.exe",
        };

    public static SystemProfile Profile(int build = 26200, bool admin = false)
        => new()
        {
            Caption = build >= 22000 ? "Windows 11 Pro" : "Windows 10 Pro",
            BuildNumber = build,
            IsAdmin = admin,
            Architecture = "X64",
            MachineName = "TEST",
            UserName = "tester",
            DotNetVersion = "9.0",
        };

    public static System.Collections.Generic.IReadOnlyList<ComponentState> DefaultComponents()
        => new[]
        {
            State("windhawk", ComponentGroup.Core, installed: false),
            State("altsnap", ComponentGroup.Core, installed: false),
            State("quicklook", ComponentGroup.Tool, installed: false),
            State("muelle", ComponentGroup.Dock, installed: false),
            State("liquidock", ComponentGroup.Dock, installed: false),
            State("frostdock", ComponentGroup.Dock, installed: false),
            State("macwin", ComponentGroup.Dock, installed: false),
        };
}
