using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using MacLike.Core.Application.Abstractions;
using MacLike.Core.Domain.Snapshot;

namespace MacLike.Core.Infrastructure.Storage;

public sealed class JsonSnapshotStore : ISnapshotStore
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
    };

    private readonly ILogService _log;

    public JsonSnapshotStore(string directory, ILogService log)
    {
        Directory = directory;
        _log = log;
        System.IO.Directory.CreateDirectory(directory);
    }

    public string Directory { get; }

    public string Save(SnapshotDocument snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        snapshot.CapturedAtUtc = snapshot.CapturedAtUtc == default ? DateTime.UtcNow : snapshot.CapturedAtUtc;

        var stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss-fff");
        var fileName = $"snapshot-{stamp}.json";
        var path = Path.Combine(Directory, fileName);
        snapshot.FileName = fileName;

        var tmp = path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(snapshot, Options), new UTF8Encoding(false));
        File.Move(tmp, path, overwrite: true);
        return path;
    }

    public IReadOnlyList<SnapshotDocument> List(int max = 20)
    {
        if (!System.IO.Directory.Exists(Directory))
        {
            return Array.Empty<SnapshotDocument>();
        }

        var files = System.IO.Directory.EnumerateFiles(Directory, "snapshot-*.json")
            .OrderByDescending(f => f, StringComparer.OrdinalIgnoreCase)
            .Take(Math.Max(1, max));

        var results = new List<SnapshotDocument>();
        foreach (var file in files)
        {
            var doc = Read(file);
            if (doc is not null)
            {
                doc.FileName = Path.GetFileName(file);
                results.Add(doc);
            }
        }

        return results;
    }

    public SnapshotDocument? Load(string fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName))
        {
            return null;
        }

        var path = Path.IsPathRooted(fileName) ? fileName : Path.Combine(Directory, fileName);
        var doc = Read(path);
        if (doc is not null)
        {
            doc.FileName = Path.GetFileName(path);
        }

        return doc;
    }

    private SnapshotDocument? Read(string path)
    {
        try
        {
            if (!File.Exists(path))
            {
                return null;
            }

            return JsonSerializer.Deserialize<SnapshotDocument>(File.ReadAllText(path, Encoding.UTF8), Options);
        }
        catch (Exception ex)
        {
            _log.Warn($"快照读取失败：{Path.GetFileName(path)}", ex);
            return null;
        }
    }
}
