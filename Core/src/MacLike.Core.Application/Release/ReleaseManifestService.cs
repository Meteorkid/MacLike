using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using MacLike.Core.Application.Abstractions;

namespace MacLike.Core.Application.Release;

/// <summary>
/// 发布完整性清单：build 生成 release.json，记录每个文件的相对路径、大小和 SHA256。
/// 校验只读目录或 zip，不联网、不自动更新。签名由 ReleaseSigningService 单独负责，
/// 清单重新生成时不继承旧签名，避免把旧签名套到新内容上。
/// </summary>
public sealed class ReleaseManifestService
{
    public const string ManifestFileName = "release.json";
    private const int MaxManifestBytes = 1024 * 1024;
    private const int MaxArchiveEntries = 4096;
    private const long MaxArchiveUncompressedBytes = 256L * 1024 * 1024;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    private readonly IFileSystem _files;
    private readonly ILogService _log;

    public ReleaseManifestService(IFileSystem files, ILogService log)
    {
        _files = files ?? throw new ArgumentNullException(nameof(files));
        _log = log ?? throw new ArgumentNullException(nameof(log));
    }

    public ReleaseManifest Create(string rootDirectory, string version, string channel = "stable")
    {
        var root = EnsureRoot(rootDirectory);
        var files = new List<ReleaseFileInfo>();
        var manifestPath = Path.Combine(root, ManifestFileName);

        foreach (var file in _files.EnumerateFiles(root, "*", true))
        {
            if (string.Equals(Path.GetFullPath(file), Path.GetFullPath(manifestPath), StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var relative = Path.GetRelativePath(root, file).Replace('\\', '/');
            if (!IsSafeRelativePath(relative))
            {
                throw new InvalidDataException("发布目录里出现不安全的相对路径：" + relative);
            }

            var bytes = _files.ReadAllBytes(file);
            files.Add(new ReleaseFileInfo
            {
                Path = relative,
                Size = bytes.LongLength,
                Sha256 = Convert.ToHexString(SHA256.HashData(bytes)),
            });
        }

        if (files.Count == 0)
        {
            throw new InvalidDataException("发布目录为空，无法生成 release.json。");
        }

        files.Sort((a, b) => StringComparer.OrdinalIgnoreCase.Compare(a.Path, b.Path));
        return new ReleaseManifest
        {
            Product = "MacLike Core",
            Version = version.Trim(),
            Channel = string.IsNullOrWhiteSpace(channel) ? "stable" : channel.Trim().ToLowerInvariant(),
            GeneratedAt = DateTimeOffset.UtcNow,
            TotalSize = files.Sum(f => f.Size),
            Files = files,
        };
    }

    public void Write(string rootDirectory, ReleaseManifest manifest)
    {
        var root = EnsureRoot(rootDirectory);
        ValidateOrThrow(manifest);
        var json = JsonSerializer.Serialize(manifest, JsonOptions) + Environment.NewLine;
        _files.WriteAllText(Path.Combine(root, ManifestFileName), json);
    }

    public ReleaseManifest Load(string manifestPath)
    {
        if (!_files.FileExists(manifestPath))
        {
            throw new FileNotFoundException("找不到发布清单：" + manifestPath, manifestPath);
        }

        var length = new FileInfo(manifestPath).Length;
        if (length > MaxManifestBytes)
        {
            throw new InvalidDataException("release.json 超过 1 MB，拒绝读取。");
        }

        return LoadText(_files.ReadAllText(manifestPath), manifestPath);
    }

    public ReleaseVerifyResult VerifyPath(string path)
    {
        try
        {
            if (_files.DirectoryExists(path))
            {
                var manifestPath = Path.Combine(path, ManifestFileName);
                if (!_files.FileExists(manifestPath))
                {
                    return Failed(path, "目录里没有 " + ManifestFileName + "；这不是完整发布包。");
                }

                return VerifyDirectory(path, Load(manifestPath));
            }

            if (_files.FileExists(path) && string.Equals(Path.GetExtension(path), ".zip", StringComparison.OrdinalIgnoreCase))
            {
                return VerifyArchive(path);
            }

            if (_files.FileExists(path))
            {
                var root = Path.GetDirectoryName(path) ?? string.Empty;
                return VerifyDirectory(root, Load(path));
            }

            return Failed(path, "路径不存在：" + path);
        }
        catch (Exception ex)
        {
            _log.Warn("发布完整性校验失败：" + path, ex);
            return Failed(path, "校验失败：" + ex.Message);
        }
    }

    public ReleaseVerifyResult VerifyDirectory(string rootDirectory, ReleaseManifest manifest)
    {
        var issues = new List<string>();
        ValidateManifest(manifest, issues);
        if (issues.Count > 0)
        {
            return new ReleaseVerifyResult
            {
                Ok = false,
                Root = rootDirectory,
                Manifest = manifest,
                Issues = issues,
                Message = "发布清单不合法：" + string.Join("；", issues.Take(5)),
            };
        }

        var root = Path.GetFullPath(rootDirectory);
        var expected = manifest.Files.ToDictionary(f => NormalizeRelative(f.Path), StringComparer.OrdinalIgnoreCase);
        var actual = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var file in _files.EnumerateFiles(root, "*", true))
        {
            var relative = Path.GetRelativePath(root, file).Replace('\\', '/');
            if (string.Equals(relative, ManifestFileName, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (!IsSafeRelativePath(relative))
            {
                issues.Add("实际文件路径不安全：" + relative);
                continue;
            }

            actual.Add(relative);
            var info = expected.GetValueOrDefault(relative);
            if (info is null)
            {
                issues.Add("多出清单外文件：" + relative);
                continue;
            }

            var size = new FileInfo(file).Length;
            if (size != info.Size)
            {
                issues.Add($"大小不符：{relative}（清单 {info.Size}，实际 {size}）");
                continue;
            }

            var hash = HashFile(file);
            if (!string.Equals(hash, info.Sha256, StringComparison.OrdinalIgnoreCase))
            {
                issues.Add("SHA256 不符：" + relative);
            }
        }

        foreach (var expectedPath in expected.Keys)
        {
            if (!actual.Contains(expectedPath))
            {
                issues.Add("缺少文件：" + expectedPath);
            }
        }

        return FinishVerify(root, manifest, issues);
    }

    public ReleaseVerifyResult VerifyArchive(string zipPath)
    {
        var issues = new List<string>();
        try
        {
            using var archive = ZipFile.OpenRead(zipPath);
            var entries = archive.Entries
                .Where(e => !e.FullName.EndsWith("/", StringComparison.Ordinal))
                .ToList();
            if (entries.Count > MaxArchiveEntries)
            {
                return Failed(zipPath, $"zip 条目超过 {MaxArchiveEntries} 个，拒绝校验。");
            }

            if (entries.Sum(e => e.Length) > MaxArchiveUncompressedBytes)
            {
                return Failed(zipPath, "zip 解压后超过 256 MB，拒绝校验。");
            }

            var manifestEntries = entries
                .Where(e => string.Equals(Path.GetFileName(e.FullName), ManifestFileName, StringComparison.OrdinalIgnoreCase))
                .ToList();
            if (manifestEntries.Count != 1)
            {
                return Failed(zipPath, "zip 里必须有一个 release.json，当前找到 " + manifestEntries.Count + " 个。");
            }

            var manifestEntry = manifestEntries[0];
            var fullName = NormalizeArchivePath(manifestEntry.FullName) ?? throw new InvalidDataException("release.json 路径不安全。");
            var slash = fullName.LastIndexOf('/');
            var prefix = slash >= 0 ? fullName[..(slash + 1)] : string.Empty;
            if (prefix.Count(c => c == '/') > 1)
            {
                return Failed(zipPath, "release.json 不在 zip 根目录或单层包根目录。");
            }

            if (manifestEntry.Length > MaxManifestBytes)
            {
                return Failed(zipPath, "release.json 超过 1 MB。");
            }

            var manifest = LoadText(ReadEntry(manifestEntry), fullName);
            var actualEntries = new Dictionary<string, ZipArchiveEntry>(StringComparer.OrdinalIgnoreCase);
            foreach (var entry in entries)
            {
                var normalized = NormalizeArchivePath(entry.FullName);
                if (normalized is null)
                {
                    issues.Add("zip 含不安全路径：" + entry.FullName);
                    continue;
                }

                if (!normalized.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                {
                    issues.Add("zip 含包根目录外文件：" + entry.FullName);
                    continue;
                }

                var relative = normalized[prefix.Length..];
                if (relative.Length == 0 || string.Equals(relative, ManifestFileName, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (!actualEntries.TryAdd(relative, entry))
                {
                    issues.Add("zip 含重复条目：" + relative);
                }
            }

            ValidateManifest(manifest, issues);
            if (issues.Count > 0)
            {
                return new ReleaseVerifyResult
                {
                    Ok = false,
                    Root = zipPath,
                    Manifest = manifest,
                    Issues = issues,
                    Message = "zip 清单不合法：" + string.Join("；", issues.Take(5)),
                };
            }

            var expected = manifest.Files.ToDictionary(f => NormalizeRelative(f.Path), StringComparer.OrdinalIgnoreCase);
            foreach (var info in expected.Values)
            {
                var entry = actualEntries.GetValueOrDefault(info.Path);
                if (entry is null)
                {
                    issues.Add("zip 缺少文件：" + info.Path);
                    continue;
                }

                if (entry.Length != info.Size)
                {
                    issues.Add($"zip 大小不符：{info.Path}（清单 {info.Size}，实际 {entry.Length}）");
                    continue;
                }

                var hash = HashEntry(entry);
                if (!string.Equals(hash, info.Sha256, StringComparison.OrdinalIgnoreCase))
                {
                    issues.Add("zip SHA256 不符：" + info.Path);
                }
            }

            foreach (var actualPath in actualEntries.Keys)
            {
                if (!expected.ContainsKey(actualPath))
                {
                    issues.Add("zip 多出清单外文件：" + actualPath);
                }
            }

            return FinishVerify(zipPath, manifest, issues);
        }
        catch (Exception ex)
        {
            _log.Warn("zip 发布校验失败：" + zipPath, ex);
            return Failed(zipPath, "zip 校验失败：" + ex.Message);
        }
    }

    public ReleaseCheckResult Check(ReleaseManifest manifest, string currentVersion)
    {
        if (!Version.TryParse(manifest.Version, out var remote) || !Version.TryParse(currentVersion, out var current))
        {
            return new ReleaseCheckResult
            {
                Status = "unknown",
                Message = $"版本号无法比较（清单 {manifest.Version}，当前 {currentVersion}）。",
                CurrentVersion = currentVersion,
                ManifestVersion = manifest.Version,
            };
        }

        var comparison = remote.CompareTo(current);
        if (comparison > 0)
        {
            return new ReleaseCheckResult
            {
                Status = "update-available",
                Message = $"发现新版本 {manifest.Version}（当前 {currentVersion}）。",
                CurrentVersion = currentVersion,
                ManifestVersion = manifest.Version,
                UpdateAvailable = true,
            };
        }

        if (comparison == 0)
        {
            return new ReleaseCheckResult
            {
                Status = "up-to-date",
                Message = $"已是最新版本 {currentVersion}。",
                CurrentVersion = currentVersion,
                ManifestVersion = manifest.Version,
            };
        }

        return new ReleaseCheckResult
        {
            Status = "installed-newer",
            Message = $"当前 {currentVersion} 比清单 {manifest.Version} 新。",
            CurrentVersion = currentVersion,
            ManifestVersion = manifest.Version,
        };
    }

    private ReleaseManifest LoadText(string text, string source)
    {
        if (Encoding.UTF8.GetByteCount(text) > MaxManifestBytes)
        {
            throw new InvalidDataException("release.json 超过 1 MB，拒绝读取。");
        }

        var manifest = JsonSerializer.Deserialize<ReleaseManifest>(text, JsonOptions)
            ?? throw new InvalidDataException("release.json 为空或格式不正确：" + source);
        ValidateOrThrow(manifest);
        return manifest;
    }

    private static void ValidateOrThrow(ReleaseManifest manifest)
    {
        var issues = new List<string>();
        ValidateManifest(manifest, issues);
        if (issues.Count > 0)
        {
            throw new InvalidDataException("发布清单不合法：" + string.Join("；", issues));
        }
    }

    private static void ValidateManifest(ReleaseManifest manifest, List<string> issues)
    {
        if (string.IsNullOrWhiteSpace(manifest.Product))
        {
            issues.Add("product 为空");
        }

        if (string.IsNullOrWhiteSpace(manifest.Version))
        {
            issues.Add("version 为空");
        }

        if (string.IsNullOrWhiteSpace(manifest.Channel))
        {
            issues.Add("channel 为空");
        }

        if (manifest.Files is null || manifest.Files.Count == 0)
        {
            issues.Add("files 为空");
            return;
        }

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        long total = 0;
        foreach (var file in manifest.Files)
        {
            var path = NormalizeRelative(file.Path ?? string.Empty);
            if (!IsSafeRelativePath(path))
            {
                issues.Add("文件路径不安全：" + (file.Path ?? "(null)"));
            }

            if (!seen.Add(path))
            {
                issues.Add("文件路径重复：" + path);
            }

            if (file.Size < 0)
            {
                issues.Add("文件大小为负：" + path);
            }
            else
            {
                total += file.Size;
            }

            var sha256 = file.Sha256 ?? string.Empty;
            if (sha256.Length != 64 || !sha256.All(Uri.IsHexDigit))
            {
                issues.Add("SHA256 不是 64 位十六进制：" + path);
            }
        }

        if (total != manifest.TotalSize)
        {
            issues.Add($"totalSize 不符（清单 {manifest.TotalSize}，实际合计 {total}）");
        }

        if (manifest.Signature is { } signature)
        {
            if (string.IsNullOrWhiteSpace(signature.Algorithm) ||
                string.IsNullOrWhiteSpace(signature.KeyId) ||
                string.IsNullOrWhiteSpace(signature.Value))
            {
                issues.Add("signature 字段不完整");
            }
            else if (signature.Value.Length > 8192)
            {
                issues.Add("signature 过长");
            }
            else
            {
                try
                {
                    Convert.FromBase64String(signature.Value);
                }
                catch (FormatException)
                {
                    issues.Add("signature 不是合法 Base64");
                }
            }
        }
    }

    private static ReleaseVerifyResult FinishVerify(string root, ReleaseManifest manifest, List<string> issues)
    {
        if (issues.Count == 0)
        {
            return new ReleaseVerifyResult
            {
                Ok = true,
                Root = root,
                Manifest = manifest,
                Message = $"发布校验通过：{manifest.Files.Count} 个文件，{manifest.TotalSize} bytes。",
            };
        }

        return new ReleaseVerifyResult
        {
            Ok = false,
            Root = root,
            Manifest = manifest,
            Issues = issues,
            Message = $"发布校验失败：{issues.Count} 项问题。",
        };
    }

    private static ReleaseVerifyResult Failed(string root, string message)
        => new()
        {
            Ok = false,
            Root = root,
            Message = message,
        };

    private string HashFile(string path)
        => Convert.ToHexString(SHA256.HashData(_files.ReadAllBytes(path)));

    private static string HashEntry(ZipArchiveEntry entry)
    {
        using var stream = entry.Open();
        return Convert.ToHexString(SHA256.HashData(stream));
    }

    private static string ReadEntry(ZipArchiveEntry entry)
    {
        using var stream = entry.Open();
        using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        return reader.ReadToEnd();
    }

    private static string EnsureRoot(string rootDirectory)
    {
        if (string.IsNullOrWhiteSpace(rootDirectory))
        {
            throw new ArgumentException("发布目录不能为空", nameof(rootDirectory));
        }

        var root = Path.GetFullPath(rootDirectory);
        if (!Directory.Exists(root))
        {
            throw new DirectoryNotFoundException("发布目录不存在：" + root);
        }

        return root;
    }

    private static string NormalizeRelative(string path)
        => path.Replace('\\', '/');

    private static string? NormalizeArchivePath(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || path.Contains('\\') || path.Contains(':'))
        {
            return null;
        }

        var normalized = path.Replace('\\', '/');
        if (normalized.StartsWith("/", StringComparison.Ordinal))
        {
            return null;
        }

        var segments = normalized.Split('/');
        if (segments.Any(s => s.Length == 0 || s == "." || s == ".."))
        {
            return null;
        }

        return normalized;
    }

    private static bool IsSafeRelativePath(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || Path.IsPathRooted(path) || path.StartsWith("/", StringComparison.Ordinal) || path.Contains(':') || path.Contains('\\'))
        {
            return false;
        }

        var segments = path.Split('/');
        return segments.All(s => s.Length > 0 && s != "." && s != "..");
    }
}
