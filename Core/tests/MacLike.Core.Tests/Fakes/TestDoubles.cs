using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MacLike.Core.Application.Abstractions;
using MacLike.Core.Application.Settings;
using MacLike.Core.Domain.Snapshot;
using MacLike.Core.Domain.Theme;

namespace MacLike.Core.Tests.Fakes;

internal sealed class FakeLog : ILogService
{
    public string LogDirectory { get; } = "mem://logs";

    public List<string> Messages { get; } = new();

    public void Info(string message) => Messages.Add("INFO " + message);

    public void Warn(string message, Exception? exception = null) => Messages.Add("WARN " + message);

    public void Error(string message, Exception? exception = null) => Messages.Add("ERROR " + message);

    public void Debug(string message) => Messages.Add("DEBUG " + message);
}

internal sealed class FakeFileSystem : IFileSystem
{
    public Dictionary<string, string> Files { get; } = new(StringComparer.OrdinalIgnoreCase);

    public Dictionary<string, byte[]> BinaryFiles { get; } = new(StringComparer.OrdinalIgnoreCase);

    public HashSet<string> Directories { get; } = new(StringComparer.OrdinalIgnoreCase);

    public string ExpandPath(string path) => path;

    public bool FileExists(string path) => Files.ContainsKey(path) || BinaryFiles.ContainsKey(path);

    public bool DirectoryExists(string path) => Directories.Contains(path);

    public string ReadAllText(string path) => Files.TryGetValue(path, out var text) ? text : throw new FileNotFoundException(path);

    public byte[] ReadAllBytes(string path) => BinaryFiles.TryGetValue(path, out var bytes) ? bytes : throw new FileNotFoundException(path);

    public void WriteAllBytes(string path, byte[] content)
    {
        BinaryFiles[path] = content;
        var dir = Path.GetDirectoryName(path);
        if (dir is not null)
        {
            Directories.Add(dir);
        }
    }

    public void WriteAllText(string path, string content)
    {
        Files[path] = content;
        var dir = Path.GetDirectoryName(path);
        if (dir is not null)
        {
            Directories.Add(dir);
        }
    }

    public void EnsureDirectory(string path) => Directories.Add(path);

    public IReadOnlyList<string> EnumerateFiles(string directory, string pattern, bool recursive = false)
        => Files.Keys.Concat(BinaryFiles.Keys)
            .Where(f => f.StartsWith(directory, StringComparison.OrdinalIgnoreCase))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

    public void DeleteFile(string path)
    {
        Files.Remove(path);
        BinaryFiles.Remove(path);
    }
}

internal sealed class RealDiskFileSystem : IFileSystem
{
    public string ExpandPath(string path) => path;

    public bool FileExists(string path) => File.Exists(path);

    public bool DirectoryExists(string path) => Directory.Exists(path);

    public string ReadAllText(string path) => File.ReadAllText(path);

    public void WriteAllText(string path, string content)
    {
        var parent = Path.GetDirectoryName(path);
        if (parent is not null)
        {
            Directory.CreateDirectory(parent);
        }

        File.WriteAllText(path, content);
    }

    public byte[] ReadAllBytes(string path) => File.ReadAllBytes(path);

    public void WriteAllBytes(string path, byte[] content)
    {
        var parent = Path.GetDirectoryName(path);
        if (parent is not null)
        {
            Directory.CreateDirectory(parent);
        }

        File.WriteAllBytes(path, content);
    }

    public void EnsureDirectory(string path) => Directory.CreateDirectory(path);

    public IReadOnlyList<string> EnumerateFiles(string directory, string pattern, bool recursive = false)
        => Directory.Exists(directory)
            ? Directory.EnumerateFiles(directory, pattern, recursive ? SearchOption.AllDirectories : SearchOption.TopDirectoryOnly)
                .OrderBy(f => f, StringComparer.OrdinalIgnoreCase)
                .ToList()
            : Array.Empty<string>();

    public void DeleteFile(string path)
    {
        if (File.Exists(path))
        {
            File.Delete(path);
        }
    }
}

internal sealed class FakeProcessService : IProcessService
{
    public HashSet<string> Running { get; } = new(StringComparer.OrdinalIgnoreCase);

    public List<string> Started { get; } = new();

    public bool IsRunning(string processName) => Running.Contains(processName);

    public bool Start(string executablePath, string? arguments = null, string? workingDirectory = null)
    {
        Started.Add(executablePath);
        return true;
    }

    public int Stop(string processName)
    {
        var removed = Running.Remove(processName) ? 1 : 0;
        return removed;
    }
}

internal sealed class FakeStartupService : IStartupService
{
    public Dictionary<string, string> Entries { get; } = new(StringComparer.OrdinalIgnoreCase);

    public IReadOnlyList<StartupEntryInfo> List()
        => Entries.Select(kv => new StartupEntryInfo(kv.Key, kv.Value)).ToList();

    public bool Exists(string label) => Entries.ContainsKey(label);

    public bool Add(string label, string targetPath, string? workingDirectory = null)
    {
        if (Entries.ContainsKey(label))
        {
            return false;
        }

        Entries[label] = targetPath;
        return true;
    }

    public bool Remove(string label) => Entries.Remove(label);
}

internal sealed class FakeRegistryQuery : IRegistryQuery
{
    public Dictionary<string, string> DisplayNames { get; } = new(StringComparer.OrdinalIgnoreCase);

    public string? FindDisplayName(string pattern) => DisplayNames.TryGetValue(pattern, out var name) ? name : null;
}

internal sealed class MemoryThemeStore : IThemeStore
{
    public MemoryThemeStore(string? themeFilePath = null)
    {
        ThemeFilePath = themeFilePath ?? "mem://theme.json";
    }

    public ThemeDocument Current { get; set; } = ThemeDocument.CreateDefault();

    public string ThemeFilePath { get; }

    public ThemeDocument Load() => Current.Clone();

    public void Save(ThemeDocument theme) => Current = theme.Clone();
}

internal sealed class MemorySnapshotStore : ISnapshotStore
{
    public List<SnapshotDocument> Items { get; } = new();

    public string Directory { get; } = "mem://snapshots";

    public string Save(SnapshotDocument snapshot)
    {
        Items.Insert(0, snapshot);
        snapshot.FileName = $"snapshot-{Items.Count:000}.json";
        return snapshot.FileName;
    }

    public IReadOnlyList<SnapshotDocument> List(int max = 20) => Items.Take(max).ToList();

    public SnapshotDocument? Load(string fileName) => Items.FirstOrDefault(i => i.FileName == fileName);
}
