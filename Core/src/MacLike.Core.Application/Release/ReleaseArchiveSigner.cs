using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using MacLike.Core.Application.Abstractions;

namespace MacLike.Core.Application.Release;

public sealed class ReleaseArchiveSignResult
{
    public required string SourceArchivePath { get; init; }

    public required string OutputArchivePath { get; init; }

    public required ReleaseManifest Manifest { get; init; }

    public ReleaseSignatureCheck? SignatureCheck { get; init; }

    public required int FileCount { get; init; }

    public required long SizeBytes { get; init; }

    public required string Message { get; init; }
}

/// <summary>
/// 对 Release zip 做“先校验、再解压、签清单、重新打包”的签名。
/// 只重打包已验证的文件，不执行包内任何内容；默认输出到独立的 -signed.zip，避免原地覆盖。
/// </summary>
public sealed class ReleaseArchiveSigner
{
    private const int MaxArchiveEntries = 4096;
    private const long MaxArchiveUncompressedBytes = 256L * 1024 * 1024;

    private readonly ReleaseManifestService _manifests;
    private readonly ReleaseSigningService _signing;
    private readonly IFileSystem _files;
    private readonly ILogService _log;

    public ReleaseArchiveSigner(
        ReleaseManifestService manifests,
        ReleaseSigningService signing,
        IFileSystem files,
        ILogService log)
    {
        _manifests = manifests ?? throw new ArgumentNullException(nameof(manifests));
        _signing = signing ?? throw new ArgumentNullException(nameof(signing));
        _files = files ?? throw new ArgumentNullException(nameof(files));
        _log = log ?? throw new ArgumentNullException(nameof(log));
    }

    public ReleaseArchiveSignResult Sign(
        string archivePath,
        string privateKeyPath,
        string keyId,
        string? outputPath = null,
        string? publicKeyPath = null,
        string? expectedFingerprint = null,
        bool overwrite = false)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(archivePath);
        ArgumentException.ThrowIfNullOrWhiteSpace(privateKeyPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(keyId);

        var source = _files.ExpandPath(archivePath.Trim());
        if (!_files.FileExists(source) ||
            !string.Equals(Path.GetExtension(source), ".zip", StringComparison.OrdinalIgnoreCase))
        {
            throw new FileNotFoundException("找不到待签名的 Release zip：" + source, source);
        }

        var integrity = _manifests.VerifyPath(source);
        if (!integrity.Ok || integrity.Manifest is null)
        {
            throw new InvalidDataException("zip 完整性校验未通过，拒绝签名：" + integrity.Message);
        }

        var destination = outputPath is null
            ? AllocateSignedPath(source)
            : _files.ExpandPath(outputPath.Trim());
        if (string.Equals(source, destination, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException("签名输出不能覆盖输入 zip；请指定不同的 --out。");
        }

        if (_files.FileExists(destination) && !overwrite)
        {
            throw new IOException("输出 zip 已存在：" + destination + "；确认覆盖请加 --yes。");
        }

        var stagingRoot = Path.Combine(
            Path.GetTempPath(),
            "MacLike",
            "release-sign",
            "zip-" + Guid.NewGuid().ToString("N"));
        var temporaryZip = Path.Combine(
            Path.GetTempPath(),
            "MacLike",
            "release-sign",
            "signed-" + Guid.NewGuid().ToString("N") + ".zip");

        try
        {
            _files.EnsureDirectory(stagingRoot);
            ExtractArchive(source, stagingRoot);

            var manifestPath = FindManifestPath(stagingRoot);
            var packageRoot = Path.GetDirectoryName(manifestPath)
                ?? throw new InvalidDataException("无法定位 zip 内的包根目录。");
            var manifest = _manifests.Load(manifestPath);
            var signed = _signing.Sign(manifest, privateKeyPath, keyId);
            _manifests.Write(packageRoot, signed);

            EnsureParentDirectory(destination);
            ZipFile.CreateFromDirectory(
                stagingRoot,
                temporaryZip,
                CompressionLevel.Optimal,
                includeBaseDirectory: false);
            if (_files.FileExists(destination))
            {
                File.Delete(destination);
            }

            File.Move(temporaryZip, destination);

            var outputIntegrity = _manifests.VerifyPath(destination);
            if (!outputIntegrity.Ok || outputIntegrity.Manifest is null)
            {
                TryDeleteFile(destination);
                throw new InvalidDataException("签名后 zip 完整性校验失败：" + outputIntegrity.Message);
            }

            var signedOutput = outputIntegrity.Manifest;
            var check = publicKeyPath is null
                ? null
                : _signing.VerifyTrusted(signedOutput, publicKeyPath, expectedFingerprint);
            var result = new ReleaseArchiveSignResult
            {
                SourceArchivePath = source,
                OutputArchivePath = destination,
                Manifest = signedOutput,
                SignatureCheck = check,
                FileCount = signedOutput.Files.Count,
                SizeBytes = new FileInfo(destination).Length,
                Message = $"已签名并写入 {destination}（{signedOutput.Files.Count} 个文件）。",
            };
            _log.Info($"Release zip 已签名：{source} → {destination}（{signedOutput.Signature?.KeyId}）");
            return result;
        }
        finally
        {
            TryDeleteTree(stagingRoot);
            TryDeleteFile(temporaryZip);
        }
    }

    private static string AllocateSignedPath(string source)
    {
        var directory = Path.GetDirectoryName(source) ?? string.Empty;
        var baseName = Path.GetFileNameWithoutExtension(source);
        var candidate = Path.Combine(directory, baseName + "-signed.zip");
        var suffix = 2;
        while (File.Exists(candidate))
        {
            candidate = Path.Combine(directory, $"{baseName}-signed-{suffix}.zip");
            suffix++;
        }

        return candidate;
    }

    private void ExtractArchive(string archivePath, string stagingRoot)
    {
        var root = Path.GetFullPath(stagingRoot);
        var rootWithSeparator = root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
            + Path.DirectorySeparatorChar;

        using var archive = ZipFile.OpenRead(archivePath);
        var entries = archive.Entries;
        if (entries.Count > MaxArchiveEntries)
        {
            throw new InvalidDataException($"zip 条目超过 {MaxArchiveEntries} 个，拒绝签名。");
        }

        long totalBytes = 0;
        foreach (var entry in entries)
        {
            var name = entry.FullName.Replace('\\', '/');
            if (string.IsNullOrWhiteSpace(name))
            {
                continue;
            }

            if (name.StartsWith("/", StringComparison.Ordinal) ||
                name.Contains(':') ||
                name.IndexOf('\0') >= 0 ||
                name.Split('/').Any(segment => segment == ".."))
            {
                throw new InvalidDataException("zip 含非法路径：" + entry.FullName);
            }

            var destination = Path.GetFullPath(Path.Combine(root, name));
            if (destination.Length <= root.Length ||
                !destination.StartsWith(rootWithSeparator, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidDataException("zip 条目越出解压目录：" + entry.FullName);
            }

            if (string.IsNullOrEmpty(entry.Name))
            {
                Directory.CreateDirectory(destination);
                continue;
            }

            totalBytes += entry.Length;
            if (totalBytes > MaxArchiveUncompressedBytes)
            {
                throw new InvalidDataException($"zip 解压后超过 {MaxArchiveUncompressedBytes / 1024 / 1024} MB，拒绝签名。");
            }

            var parent = Path.GetDirectoryName(destination);
            if (parent is not null)
            {
                Directory.CreateDirectory(parent);
            }

            using var input = entry.Open();
            using var output = new FileStream(destination, FileMode.Create, FileAccess.Write, FileShare.None);
            input.CopyTo(output);
        }
    }

    private string FindManifestPath(string stagingRoot)
    {
        var manifests = _files.EnumerateFiles(stagingRoot, ReleaseManifestService.ManifestFileName, true);
        if (manifests.Count != 1)
        {
            throw new InvalidDataException("zip 里必须有一个 release.json。");
        }

        var relative = Path.GetRelativePath(stagingRoot, manifests[0]);
        var segments = relative.Split(new[] { Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar }, StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length == 0 || segments.Length > 2 || !string.Equals(segments[^1], ReleaseManifestService.ManifestFileName, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException("release.json 不在 zip 根目录或单层包根目录。");
        }

        return manifests[0];
    }

    private static void EnsureParentDirectory(string path)
    {
        var parent = Path.GetDirectoryName(path);
        if (!string.IsNullOrWhiteSpace(parent))
        {
            Directory.CreateDirectory(parent);
        }
    }

    private static void TryDeleteTree(string path)
    {
        try
        {
            if (Directory.Exists(path))
            {
                Directory.Delete(path, recursive: true);
            }
        }
        catch
        {
            // 临时目录清理失败不应掩盖签名/重打包结果。
        }
    }

    private static void TryDeleteFile(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch
        {
            // 同上。
        }
    }
}
