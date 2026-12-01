using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using MacLike.Core.Application.Abstractions;

namespace MacLike.Core.Infrastructure.Startup;

/// <summary>
/// 启动文件夹方案：只写 "MacLike - *.lnk"，卸载时删得干净，也不碰注册表 Run。
/// 没有 WScript.Shell 时退化成 .cmd，仍然可用。
/// </summary>
public sealed class StartupService : IStartupService
{
    private const string Prefix = "MacLike - ";

    private readonly string _folder;

    public StartupService()
        : this(Environment.GetFolderPath(Environment.SpecialFolder.Startup))
    {
    }

    public StartupService(string startupFolder)
    {
        _folder = startupFolder;
    }

    public IReadOnlyList<StartupEntryInfo> List()
    {
        if (!Directory.Exists(_folder))
        {
            return Array.Empty<StartupEntryInfo>();
        }

        var entries = new List<StartupEntryInfo>();
        foreach (var lnk in Directory.EnumerateFiles(_folder, Prefix + "*.lnk", SearchOption.TopDirectoryOnly))
        {
            entries.Add(new StartupEntryInfo(LabelOf(lnk), TryReadShortcutTarget(lnk) ?? string.Empty));
        }

        foreach (var cmd in Directory.EnumerateFiles(_folder, Prefix + "*.cmd", SearchOption.TopDirectoryOnly))
        {
            var label = LabelOf(cmd);
            if (entries.Any(e => string.Equals(e.Label, label, StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }

            entries.Add(new StartupEntryInfo(label, ReadCmdTarget(cmd) ?? string.Empty));
        }

        return entries.OrderBy(e => e.Label, StringComparer.OrdinalIgnoreCase).ToList();
    }

    public bool Exists(string label)
        => File.Exists(LnkPath(label)) || File.Exists(CmdPath(label));

    public bool Add(string label, string targetPath, string? workingDirectory = null)
    {
        if (string.IsNullOrWhiteSpace(label) || string.IsNullOrWhiteSpace(targetPath))
        {
            return false;
        }

        if (Exists(label))
        {
            return false;
        }

        Directory.CreateDirectory(_folder);
        if (TryCreateShortcut(LnkPath(label), targetPath, workingDirectory))
        {
            return true;
        }

        var content = new StringBuilder()
            .AppendLine("@echo off")
            .AppendLine("rem MacLike target=" + targetPath)
            .AppendLine("start \"\" \"" + targetPath + "\"")
            .ToString();
        File.WriteAllText(CmdPath(label), content, new UTF8Encoding(false));
        return true;
    }

    public bool Remove(string label)
    {
        var lnk = LnkPath(label);
        var cmd = CmdPath(label);
        var removed = false;

        if (File.Exists(lnk))
        {
            File.Delete(lnk);
            removed = true;
        }

        if (File.Exists(cmd))
        {
            File.Delete(cmd);
            removed = true;
        }

        return removed;
    }

    private string LnkPath(string label) => Path.Combine(_folder, Prefix + Sanitize(label) + ".lnk");

    private string CmdPath(string label) => Path.Combine(_folder, Prefix + Sanitize(label) + ".cmd");

    private static string LabelOf(string path)
    {
        var name = Path.GetFileNameWithoutExtension(path);
        return name.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase) ? name[Prefix.Length..] : name;
    }

    private static string Sanitize(string label)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var chars = label.Trim().Select(c => invalid.Contains(c) ? '_' : c).ToArray();
        return new string(chars);
    }

    private static bool TryCreateShortcut(string lnkPath, string targetPath, string? workingDirectory)
    {
        try
        {
            var shellType = Type.GetTypeFromProgID("WScript.Shell");
            if (shellType is null)
            {
                return false;
            }

            var shell = Activator.CreateInstance(shellType);
            var shortcut = shellType.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { lnkPath });
            if (shortcut is null)
            {
                return false;
            }

            var type = shortcut.GetType();
            type.InvokeMember("TargetPath", BindingFlags.SetProperty, null, shortcut, new object[] { targetPath });
            type.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, shortcut,
                new object[] { workingDirectory ?? Path.GetDirectoryName(targetPath) ?? string.Empty });
            type.InvokeMember("Description", BindingFlags.SetProperty, null, shortcut, new object[] { "MacLike 组件" });
            type.InvokeMember("IconLocation", BindingFlags.SetProperty, null, shortcut, new object[] { targetPath + ",0" });
            type.InvokeMember("Save", BindingFlags.InvokeMethod, null, shortcut, null);
            return File.Exists(lnkPath);
        }
        catch
        {
            return false;
        }
    }

    private static string? TryReadShortcutTarget(string lnkPath)
    {
        try
        {
            var shellType = Type.GetTypeFromProgID("WScript.Shell");
            if (shellType is null)
            {
                return null;
            }

            var shell = Activator.CreateInstance(shellType);
            var shortcut = shellType.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { lnkPath });
            if (shortcut is null)
            {
                return null;
            }

            return shortcut.GetType().InvokeMember("TargetPath", BindingFlags.GetProperty, null, shortcut, null) as string;
        }
        catch
        {
            return null;
        }
    }

    private static string? ReadCmdTarget(string path)
    {
        try
        {
            const string marker = "rem MacLike target=";
            var line = File.ReadAllLines(path)
                .FirstOrDefault(l => l.StartsWith(marker, StringComparison.OrdinalIgnoreCase));
            return line is null ? null : line[marker.Length..].Trim();
        }
        catch
        {
            return null;
        }
    }
}
