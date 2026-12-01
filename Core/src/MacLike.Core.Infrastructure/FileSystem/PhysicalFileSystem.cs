using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using MacLike.Core.Application.Abstractions;

namespace MacLike.Core.Infrastructure.FileSystem;

/// <summary>真实文件系统实现。所有写入自动建目录，UTF-8 无 BOM。</summary>
public sealed class PhysicalFileSystem : IFileSystem
{
    public string ExpandPath(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return string.Empty;
        }

        return Environment.ExpandEnvironmentVariables(path.Trim());
    }

    public bool FileExists(string path) => !string.IsNullOrWhiteSpace(path) && File.Exists(ExpandPath(path));

    public bool DirectoryExists(string path) => !string.IsNullOrWhiteSpace(path) && Directory.Exists(ExpandPath(path));

    public string ReadAllText(string path) => File.ReadAllText(ExpandPath(path), Encoding.UTF8);

    public byte[] ReadAllBytes(string path) => File.ReadAllBytes(ExpandPath(path));

    public void WriteAllBytes(string path, byte[] content)
    {
        var full = ExpandPath(path);
        var dir = Path.GetDirectoryName(full);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }

        var tmp = full + ".tmp-" + Guid.NewGuid().ToString("N");
        File.WriteAllBytes(tmp, content);
        File.Move(tmp, full, overwrite: true);
    }

    public void WriteAllText(string path, string content)
    {
        var full = ExpandPath(path);
        var dir = Path.GetDirectoryName(full);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }

        var tmp = full + ".tmp";
        File.WriteAllText(tmp, content, new UTF8Encoding(false));
        File.Move(tmp, full, overwrite: true);
    }

    public void EnsureDirectory(string path)
    {
        var full = ExpandPath(path);
        if (!string.IsNullOrEmpty(full))
        {
            Directory.CreateDirectory(full);
        }
    }

    public IReadOnlyList<string> EnumerateFiles(string directory, string pattern, bool recursive = false)
    {
        var full = ExpandPath(directory);
        if (!Directory.Exists(full))
        {
            return Array.Empty<string>();
        }

        try
        {
            return Directory.EnumerateFiles(full, pattern, recursive ? SearchOption.AllDirectories : SearchOption.TopDirectoryOnly)
                .OrderBy(f => f, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }
        catch
        {
            return Array.Empty<string>();
        }
    }

    public void DeleteFile(string path)
    {
        var full = ExpandPath(path);
        if (File.Exists(full))
        {
            File.Delete(full);
        }
    }
}
