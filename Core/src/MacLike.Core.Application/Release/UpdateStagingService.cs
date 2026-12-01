using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using MacLike.Core.Application.Abstractions;

namespace MacLike.Core.Application.Release;

public sealed class UpdateStagingResult
{
    public required bool Ok { get; init; }

    public required string Message { get; init; }

    public string? Version { get; init; }

    public string? StagingRoot { get; init; }

    public ReleaseManifest? Manifest { get; init; }

    public ReleaseSignatureCheck? SignatureCheck { get; init; }

    public int FileCount { get; init; }

    public long TotalSize { get; init; }

    public bool AlreadyStaged { get; init; }

    public bool RequiresOverwriteConfirmation { get; init; }

    public IReadOnlyList<string> Issues { get; init; } = Array.Empty<string>();
}

public enum UpdateStagingMetadataStatus
{
    Missing,
    Legacy,
    Valid,
    Unsupported,
    Corrupt,
}

public sealed class StagedUpdateInfo
{
    public required string Version { get; init; }

    public required string PackageRoot { get; init; }

    public required string AppRoot { get; init; }

    public required bool AppExists { get; init; }

    public required bool IntegrityOk { get; init; }

    public required string IntegrityMessage { get; init; }

    public int FileCount { get; init; }

    public long TotalSize { get; init; }

    public DateTimeOffset? StagedAt { get; init; }

    public string? ArchiveSha256 { get; init; }

    public string? SignatureKeyId { get; init; }

    public bool SignatureVerified { get; init; }

    public bool NewerThanCurrent { get; init; }

    public UpdateStagingMetadataStatus MetadataStatus { get; init; }

    public int MetadataSchemaVersion { get; init; }

    public bool MetadataOk { get; init; }

    public string MetadataMessage { get; init; } = string.Empty;

    public IReadOnlyList<string> Issues { get; init; } = Array.Empty<string>();
}

public sealed class UpdateStagingListResult
{
    public required bool Ok { get; init; }

    public required string Message { get; init; }

    public IReadOnlyList<StagedUpdateInfo> Updates { get; init; } = Array.Empty<StagedUpdateInfo>();
}

public sealed class UpdateStagingVerifyResult
{
    public required bool Ok { get; init; }

    public required string Message { get; init; }

    public string Target { get; init; } = string.Empty;

    public IReadOnlyList<StagedUpdateInfo> Updates { get; init; } = Array.Empty<StagedUpdateInfo>();

    public IReadOnlyList<string> Issues { get; init; } = Array.Empty<string>();
}

public sealed class UpdateStagingStatsResult
{
    public required bool Ok { get; init; }

    public required string Message { get; init; }

    public IReadOnlyList<string> Versions { get; init; } = Array.Empty<string>();

    public int StagedVersionCount { get; init; }

    public long TotalBytes { get; init; }

    public long PayloadBytes { get; init; }

    public int UpdatableCount { get; init; }

    public int TemporaryResidualCount { get; init; }

    public long TemporaryResidualBytes { get; init; }

    public IReadOnlyList<string> Issues { get; init; } = Array.Empty<string>();
}

public sealed class UpdateStagingCleanResult
{
    public required bool Ok { get; init; }

    public required string Message { get; init; }

    public bool RequiresConfirmation { get; init; }

    public IReadOnlyList<string> RemovedVersions { get; init; } = Array.Empty<string>();

    public long RemovedBytes { get; init; }

    public IReadOnlyList<string> Issues { get; init; } = Array.Empty<string>();
}

public sealed class UpdateStagingPruneResult
{
    public required bool Ok { get; init; }

    public required string Message { get; init; }

    public bool RequiresConfirmation { get; init; }

    public IReadOnlyList<string> RemovedEntries { get; init; } = Array.Empty<string>();

    public long RemovedBytes { get; init; }

    public IReadOnlyList<string> Issues { get; init; } = Array.Empty<string>();
}

/// <summary>
/// 把完整性校验通过的 Release zip 解压到独立暂存区，供后续更新使用。
/// 只写数据根下的 updates\&lt;版本&gt;，绝不覆盖当前安装目录；应用动作必须单独实现并显式确认。
/// </summary>
public sealed class UpdateStagingService
{
    public const string StagingMetadataFileName = "staging.json";
    public const int CurrentStagingSchemaVersion = 1;
    private const int MaxArchiveEntries = 4096;
    private const long MaxArchiveUncompressedBytes = 256L * 1024 * 1024;
    private static readonly TimeSpan DefaultStagingLockTimeout = TimeSpan.FromSeconds(30);
    private static readonly string[] TemporaryDirectoryPrefixes = { ".extract-", ".stage-", ".old-" };

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    private readonly ReleaseManifestService _manifests;
    private readonly ReleaseSigningService _signing;
    private readonly IFileSystem _files;
    private readonly ILogService _log;
    private readonly TimeSpan _stagingLockTimeout;

    public UpdateStagingService(
        ReleaseManifestService manifests,
        ReleaseSigningService signing,
        IFileSystem files,
        ILogService log,
        TimeSpan? stagingLockTimeout = null)
    {
        _manifests = manifests ?? throw new ArgumentNullException(nameof(manifests));
        _signing = signing ?? throw new ArgumentNullException(nameof(signing));
        _files = files ?? throw new ArgumentNullException(nameof(files));
        _log = log ?? throw new ArgumentNullException(nameof(log));
        _stagingLockTimeout = stagingLockTimeout ?? DefaultStagingLockTimeout;
        if (_stagingLockTimeout <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(stagingLockTimeout), "暂存操作锁等待时间必须大于零。");
        }
    }

    public UpdateStagingResult Stage(
        string archivePath,
        string currentVersion,
        string updatesRoot,
        string? publicKeyPath = null,
        string? expectedFingerprint = null,
        bool requireSignature = false,
        bool overwrite = false)
    {
        var extractRoot = string.Empty;
        var temporaryStage = string.Empty;
        var backupStage = string.Empty;
        try
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(archivePath);
            ArgumentException.ThrowIfNullOrWhiteSpace(currentVersion);
            ArgumentException.ThrowIfNullOrWhiteSpace(updatesRoot);

            var source = _files.ExpandPath(archivePath.Trim());
            if (!_files.FileExists(source) ||
                !string.Equals(Path.GetExtension(source), ".zip", StringComparison.OrdinalIgnoreCase))
            {
                return Failed("更新暂存只接受存在的 .zip 发布包：" + source);
            }

            var integrity = _manifests.VerifyPath(source);
            if (!integrity.Ok || integrity.Manifest is null)
            {
                return Failed(
                    integrity.Message +
                    (integrity.Issues.Count == 0 ? string.Empty : " " + integrity.Issues[0]),
                    integrity.Issues);
            }

            var manifest = integrity.Manifest;
            var versionText = manifest.Version.Trim();
            if (!Version.TryParse(versionText, out _) || !IsSafeVersionDirectory(versionText))
            {
                return Failed("发布清单版本号不能安全用作暂存目录名：" + versionText);
            }

            var check = _manifests.Check(manifest, currentVersion);
            if (!check.UpdateAvailable)
            {
                return Failed("不暂存：更新包版本 " + manifest.Version + " 不高于当前 " + currentVersion + "。");
            }

            ReleaseSignatureCheck? signatureCheck = null;
            if (!string.IsNullOrWhiteSpace(expectedFingerprint) && string.IsNullOrWhiteSpace(publicKeyPath))
            {
                return Failed("提供了期望指纹，但没有提供公钥文件，拒绝暂存。");
            }

            if (!string.IsNullOrWhiteSpace(publicKeyPath))
            {
                signatureCheck = _signing.VerifyTrusted(
                    manifest,
                    publicKeyPath.Trim(),
                    string.IsNullOrWhiteSpace(expectedFingerprint) ? null : expectedFingerprint.Trim());
                if (!signatureCheck.Ok)
                {
                    return Failed("更新包签名验证失败，拒绝暂存：" + signatureCheck.Message, signatureCheck: signatureCheck);
                }
            }
            else if (requireSignature)
            {
                return Failed("要求有效签名，但没有提供公钥，拒绝暂存。");
            }

            var updates = Path.GetFullPath(_files.ExpandPath(updatesRoot.Trim()));
            using var operationLock = AcquireOperationLock(updates, out var lockError);
            if (operationLock is null)
            {
                return Failed(lockError ?? "无法获取暂存操作锁。");
            }

            _files.EnsureDirectory(updates);
            var targetStage = Path.Combine(updates, versionText);
            if (!IsInsideDirectory(targetStage, updates))
            {
                return Failed("暂存目录越出 updates 根目录：" + targetStage);
            }

            var archiveSha256 = HashFile(source);
            if (Directory.Exists(targetStage))
            {
                var existing = InspectStagedUpdate(targetStage, currentVersion);
                if (string.Equals(existing.ArchiveSha256, archiveSha256, StringComparison.OrdinalIgnoreCase) &&
                    existing.IntegrityOk)
                {
                    return new UpdateStagingResult
                    {
                        Ok = true,
                        AlreadyStaged = true,
                        Message = $"该更新包已暂存且内容一致：{manifest.Version}，{existing.FileCount} 个文件。当前程序未替换。",
                        Version = manifest.Version.Trim(),
                        StagingRoot = Path.Combine(targetStage, "app"),
                        Manifest = existing.Manifest,
                        SignatureCheck = signatureCheck,
                        FileCount = existing.FileCount,
                        TotalSize = existing.TotalSize,
                    };
                }

                if (!overwrite)
                {
                    return Failed(
                        $"同版本暂存目录已存在且内容不同：{manifest.Version}。确认覆盖暂存区请加 --yes；当前程序仍不会被替换。",
                        requiresOverwriteConfirmation: true);
                }
            }

            extractRoot = Path.Combine(updates, ".extract-" + Guid.NewGuid().ToString("N"));
            temporaryStage = Path.Combine(updates, ".stage-" + Guid.NewGuid().ToString("N"));
            backupStage = Path.Combine(updates, ".old-" + Guid.NewGuid().ToString("N"));
            _files.EnsureDirectory(extractRoot);
            ExtractArchive(source, extractRoot);

            var manifestPath = FindManifestPath(extractRoot);
            var packageRoot = Path.GetDirectoryName(manifestPath)
                ?? throw new InvalidDataException("无法定位 zip 内的包根目录。");
            var extractedVerify = _manifests.VerifyDirectory(packageRoot, manifest);
            if (!extractedVerify.Ok)
            {
                return Failed(
                    "解压后的文件完整性校验失败：" + extractedVerify.Message,
                    extractedVerify.Issues);
            }

            _files.EnsureDirectory(temporaryStage);
            var appRoot = Path.Combine(temporaryStage, "app");
            Directory.Move(packageRoot, appRoot);

            var metadata = new StagingMetadata
            {
                SchemaVersion = CurrentStagingSchemaVersion,
                Product = manifest.Product,
                Version = manifest.Version.Trim(),
                ArchiveName = Path.GetFileName(source),
                ArchiveSha256 = archiveSha256,
                FileCount = manifest.Files.Count,
                TotalSize = manifest.TotalSize,
                StagedAt = DateTimeOffset.UtcNow,
                Signatures = manifest.Signature is null
                    ? null
                    : new StagingSignatureMetadata
                    {
                        KeyId = manifest.Signature.KeyId,
                        Algorithm = manifest.Signature.Algorithm,
                        Verified = signatureCheck?.Ok ?? false,
                        PublicKeyFingerprint = signatureCheck?.PublicKeyFingerprint,
                    },
            };
            _files.WriteAllText(
                Path.Combine(temporaryStage, StagingMetadataFileName),
                JsonSerializer.Serialize(metadata, JsonOptions) + Environment.NewLine);

            var hadPrevious = Directory.Exists(targetStage);
            if (hadPrevious)
            {
                Directory.Move(targetStage, backupStage);
            }

            try
            {
                Directory.Move(temporaryStage, targetStage);
            }
            catch
            {
                if (hadPrevious && Directory.Exists(backupStage) && !Directory.Exists(targetStage))
                {
                    Directory.Move(backupStage, targetStage);
                }

                throw;
            }

            if (Directory.Exists(backupStage))
            {
                Directory.Delete(backupStage, recursive: true);
            }

            var signatureText = manifest.Signature is null
                ? "清单未签名"
                : (signatureCheck?.Ok == true ? "签名验证通过" : "清单带签名但尚未验签");
            var message = $"更新包已暂存：{manifest.Version}，{manifest.Files.Count} 个文件，{manifest.TotalSize} bytes。"
                + $" 位置 {Path.Combine(targetStage, "app")}；{signatureText}；当前程序未替换。";
            _log.Info($"更新包已暂存：{source} → {targetStage}（{manifest.Version}）");
            return new UpdateStagingResult
            {
                Ok = true,
                Message = message,
                Version = manifest.Version,
                StagingRoot = Path.Combine(targetStage, "app"),
                Manifest = manifest,
                SignatureCheck = signatureCheck,
                FileCount = manifest.Files.Count,
                TotalSize = manifest.TotalSize,
            };
        }
        catch (Exception ex)
        {
            _log.Warn("更新包暂存失败：" + archivePath, ex);
            return Failed("更新包暂存失败：" + ex.Message);
        }
        finally
        {
            TryDeleteTree(extractRoot);
            TryDeleteTree(temporaryStage);
            TryDeleteTree(backupStage);
        }
    }

    public UpdateStagingListResult List(string updatesRoot, string currentVersion)
    {
        try
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(updatesRoot);
            ArgumentException.ThrowIfNullOrWhiteSpace(currentVersion);
            var root = Path.GetFullPath(_files.ExpandPath(updatesRoot.Trim()));
            if (!Directory.Exists(root))
            {
                return new UpdateStagingListResult
                {
                    Ok = true,
                    Message = "暂无暂存更新。",
                };
            }

            var updates = new List<StagedUpdateInfo>();
            foreach (var directory in Directory.EnumerateDirectories(root))
            {
                var name = Path.GetFileName(directory);
                if (name.StartsWith(".", StringComparison.Ordinal) || !IsStagingDirectory(directory))
                {
                    continue;
                }

                var inspection = InspectStagedUpdate(directory, currentVersion);
                updates.Add(ToStagedUpdateInfo(directory, inspection));
            }

            updates.Sort((a, b) =>
            {
                var versionCompare = CompareVersions(b.Version, a.Version);
                return versionCompare != 0 ? versionCompare : StringComparer.OrdinalIgnoreCase.Compare(a.Version, b.Version);
            });

            return new UpdateStagingListResult
            {
                Ok = true,
                Message = updates.Count == 0
                    ? "暂无暂存更新。"
                    : $"已暂存 {updates.Count} 个版本。",
                Updates = updates,
            };
        }
        catch (Exception ex)
        {
            _log.Warn("读取暂存更新列表失败", ex);
            return new UpdateStagingListResult
            {
                Ok = false,
                Message = "读取暂存更新列表失败：" + ex.Message,
            };
        }
    }

    public UpdateStagingStatsResult Stats(string updatesRoot, string currentVersion)
    {
        try
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(updatesRoot);
            ArgumentException.ThrowIfNullOrWhiteSpace(currentVersion);

            var list = List(updatesRoot, currentVersion);
            if (!list.Ok)
            {
                return new UpdateStagingStatsResult
                {
                    Ok = false,
                    Message = "读取暂存统计失败：" + list.Message,
                };
            }

            var root = Path.GetFullPath(_files.ExpandPath(updatesRoot.Trim()));
            var issues = new List<string>();
            long totalBytes = 0;
            long payloadBytes = 0;
            var updatableCount = 0;
            foreach (var update in list.Updates)
            {
                payloadBytes += update.TotalSize;
                if (IsReparsePoint(update.PackageRoot))
                {
                    issues.Add($"{update.Version}：暂存目录是重解析点，未计入占用字节。");
                }
                else
                {
                    totalBytes += MeasureDirectory(update.PackageRoot);
                }

                if (update.IntegrityOk && update.MetadataOk && update.NewerThanCurrent)
                {
                    updatableCount++;
                }
            }

            var temporaryResidualCount = 0;
            long temporaryResidualBytes = 0;
            if (Directory.Exists(root))
            {
                foreach (var directory in Directory.EnumerateDirectories(root))
                {
                    var name = Path.GetFileName(directory);
                    if (!IsKnownTemporaryDirectory(name))
                    {
                        continue;
                    }

                    temporaryResidualCount++;
                    if (IsReparsePoint(directory))
                    {
                        issues.Add($"{name}：临时残留是重解析点，未计入占用字节。");
                    }
                    else
                    {
                        temporaryResidualBytes += MeasureDirectory(directory);
                    }
                }
            }

            var versions = list.Updates.Select(update => update.Version).ToArray();
            var versionText = versions.Length == 0
                ? "暂无暂存版本"
                : $"暂存 {versions.Length} 个版本，共 {totalBytes} bytes（内容 {payloadBytes} bytes）";
            var residualText = temporaryResidualCount == 0
                ? "临时残留 0 项"
                : $"临时残留 {temporaryResidualCount} 项，共 {temporaryResidualBytes} bytes";
            var message = $"{versionText}；可更新 {updatableCount} 个；{residualText}。当前程序未替换。";
            if (issues.Count > 0)
            {
                message += $" 有 {issues.Count} 项需注意。";
            }

            return new UpdateStagingStatsResult
            {
                Ok = true,
                Message = message,
                Versions = versions,
                StagedVersionCount = versions.Length,
                TotalBytes = totalBytes,
                PayloadBytes = payloadBytes,
                UpdatableCount = updatableCount,
                TemporaryResidualCount = temporaryResidualCount,
                TemporaryResidualBytes = temporaryResidualBytes,
                Issues = issues,
            };
        }
        catch (Exception ex)
        {
            _log.Warn("读取暂存统计失败", ex);
            return new UpdateStagingStatsResult
            {
                Ok = false,
                Message = "读取暂存统计失败：" + ex.Message,
            };
        }
    }

    public UpdateStagingVerifyResult Verify(
        string updatesRoot,
        string targetVersion,
        bool all = false,
        string currentVersion = "")
    {
        try
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(updatesRoot);
            ArgumentException.ThrowIfNullOrWhiteSpace(targetVersion);
            ArgumentException.ThrowIfNullOrWhiteSpace(currentVersion);

            var root = Path.GetFullPath(_files.ExpandPath(updatesRoot.Trim()));
            var target = all || string.Equals(targetVersion, "all", StringComparison.OrdinalIgnoreCase)
                ? "all"
                : targetVersion.Trim();
            if (!Directory.Exists(root))
            {
                return new UpdateStagingVerifyResult
                {
                    Ok = false,
                    Target = target,
                    Message = "暂存目录不存在，无法验证。",
                };
            }

            var candidates = new List<string>();
            if (target == "all")
            {
                candidates.AddRange(Directory.EnumerateDirectories(root)
                    .Where(directory =>
                    {
                        var name = Path.GetFileName(directory);
                        return !name.StartsWith(".", StringComparison.Ordinal) && IsStagingDirectory(directory);
                    }));
            }
            else
            {
                if (!IsSafeVersionDirectory(target))
                {
                    return new UpdateStagingVerifyResult
                    {
                        Ok = false,
                        Target = target,
                        Message = "版本号不能安全用作暂存目录名：" + target,
                    };
                }

                var candidate = Path.Combine(root, target);
                if (!IsInsideDirectory(candidate, root))
                {
                    return new UpdateStagingVerifyResult
                    {
                        Ok = false,
                        Target = target,
                        Message = "暂存目录越出 updates 根目录：" + candidate,
                    };
                }

                if (!Directory.Exists(candidate))
                {
                    return new UpdateStagingVerifyResult
                    {
                        Ok = false,
                        Target = target,
                        Message = "该版本没有暂存目录：" + target,
                    };
                }

                if (!IsStagingDirectory(candidate))
                {
                    return new UpdateStagingVerifyResult
                    {
                        Ok = false,
                        Target = target,
                        Message = "目标目录不是 MacLike 暂存更新，拒绝验证：" + candidate,
                    };
                }

                candidates.Add(candidate);
            }

            if (candidates.Count == 0)
            {
                return new UpdateStagingVerifyResult
                {
                    Ok = true,
                    Target = target,
                    Message = "暂无暂存更新，无需验证。",
                };
            }

            var updates = new List<StagedUpdateInfo>();
            var issues = new List<string>();
            foreach (var candidate in candidates)
            {
                var inspection = InspectStagedUpdate(candidate, currentVersion);
                var update = ToStagedUpdateInfo(candidate, inspection);
                updates.Add(update);

                if (!update.IntegrityOk)
                {
                    issues.Add($"{update.Version}：{update.IntegrityMessage}");
                }

                foreach (var issue in update.Issues)
                {
                    var text = $"{update.Version}：{issue}";
                    if (!issues.Contains(text, StringComparer.Ordinal))
                    {
                        issues.Add(text);
                    }
                }
            }

            updates.Sort((a, b) =>
            {
                var versionCompare = CompareVersions(b.Version, a.Version);
                return versionCompare != 0 ? versionCompare : StringComparer.OrdinalIgnoreCase.Compare(a.Version, b.Version);
            });

            var ok = issues.Count == 0;
            var first = updates.Count == 1 ? updates[0] : null;
            var signature = first is null
                ? string.Empty
                : (first.SignatureKeyId is null
                    ? "未签名"
                    : (first.SignatureVerified ? "已验签" : "带签名未验签"));
            var message = target == "all"
                ? (ok
                    ? $"已验证 {updates.Count} 个暂存版本，全部完整。当前程序未替换。"
                    : $"验证 {updates.Count} 个暂存版本，发现 {issues.Count} 个问题。")
                : (ok
                    ? $"暂存版本 {first!.Version} 验证通过：{first.FileCount} 个文件，{first.TotalSize} bytes；{signature}。当前程序未替换。"
                    : $"暂存版本 {target} 验证失败：{(first?.Issues.FirstOrDefault() ?? first?.IntegrityMessage ?? "完整性异常").TrimEnd('。', '.')}。");

            return new UpdateStagingVerifyResult
            {
                Ok = ok,
                Target = target,
                Message = message,
                Updates = updates,
                Issues = issues,
            };
        }
        catch (Exception ex)
        {
            _log.Warn("验证暂存更新失败", ex);
            return new UpdateStagingVerifyResult
            {
                Ok = false,
                Target = targetVersion,
                Message = "验证暂存更新失败：" + ex.Message,
            };
        }
    }

    public UpdateStagingCleanResult Clean(
        string updatesRoot,
        string targetVersion,
        bool all = false,
        bool confirmed = false)
    {
        try
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(updatesRoot);
            ArgumentException.ThrowIfNullOrWhiteSpace(targetVersion);
            if (!confirmed)
            {
                return new UpdateStagingCleanResult
                {
                    Ok = false,
                    RequiresConfirmation = true,
                    Message = "清理暂存区需要明确确认；请加 --yes。",
                };
            }

            var root = Path.GetFullPath(_files.ExpandPath(updatesRoot.Trim()));
            if (!Directory.Exists(root))
            {
                return new UpdateStagingCleanResult
                {
                    Ok = true,
                    Message = "暂存目录不存在，无需清理。",
                };
            }

            if (IsReparsePoint(root))
            {
                return new UpdateStagingCleanResult
                {
                    Ok = false,
                    Message = "updates 根目录是重解析点，拒绝清理：" + root,
                };
            }

            using var operationLock = AcquireOperationLock(root, out var lockError);
            if (operationLock is null)
            {
                return new UpdateStagingCleanResult
                {
                    Ok = false,
                    Message = lockError ?? "无法获取暂存操作锁。",
                };
            }

            var candidates = new List<string>();
            if (all || string.Equals(targetVersion, "all", StringComparison.OrdinalIgnoreCase))
            {
                foreach (var directory in Directory.EnumerateDirectories(root))
                {
                    var name = Path.GetFileName(directory);
                    if (!name.StartsWith(".", StringComparison.Ordinal) &&
                        IsVersionDirectoryName(name) &&
                        IsStagingDirectory(directory))
                    {
                        candidates.Add(directory);
                    }
                }
            }
            else
            {
                var versionText = targetVersion.Trim();
                if (!IsVersionDirectoryName(versionText))
                {
                    return new UpdateStagingCleanResult
                    {
                        Ok = false,
                        Message = "目标目录不是可识别的暂存版本目录名：" + versionText,
                    };
                }

                var candidate = Path.Combine(root, versionText);
                if (!IsInsideDirectory(candidate, root))
                {
                    return new UpdateStagingCleanResult
                    {
                        Ok = false,
                        Message = "暂存目录越出 updates 根目录：" + candidate,
                    };
                }

                if (!Directory.Exists(candidate))
                {
                    return new UpdateStagingCleanResult
                    {
                        Ok = true,
                        Message = "该版本没有暂存目录：" + versionText,
                    };
                }

                if (!IsStagingDirectory(candidate))
                {
                    return new UpdateStagingCleanResult
                    {
                        Ok = false,
                        Message = "目标目录不是 MacLike 暂存更新，拒绝删除：" + candidate,
                    };
                }

                candidates.Add(candidate);
            }

            if (candidates.Count == 0)
            {
                return new UpdateStagingCleanResult
                {
                    Ok = true,
                    Message = "没有可清理的暂存版本。",
                };
            }

            var removed = new List<string>();
            var issues = new List<string>();
            long removedBytes = 0;
            foreach (var candidate in candidates)
            {
                var version = Path.GetFileName(candidate);
                if (ContainsReparsePoint(candidate))
                {
                    issues.Add($"{version}：目录树含重解析点，拒绝清理。");
                    continue;
                }

                var bytes = MeasureDirectory(candidate);
                try
                {
                    Directory.Delete(candidate, recursive: true);
                    removed.Add(version);
                    removedBytes += bytes;
                    _log.Info("已清理暂存更新：" + candidate);
                }
                catch (Exception ex)
                {
                    issues.Add($"{version}：{ex.Message}");
                }
            }

            return new UpdateStagingCleanResult
            {
                Ok = issues.Count == 0,
                RemovedVersions = removed,
                RemovedBytes = removedBytes,
                Issues = issues,
                Message = issues.Count == 0
                    ? $"已清理 {removed.Count} 个暂存版本：{string.Join("、", removed)}，共 {removedBytes} bytes。当前程序未改动。"
                    : $"清理完成，但有 {issues.Count} 个目录失败。",
            };
        }
        catch (Exception ex)
        {
            _log.Warn("清理暂存更新失败", ex);
            return new UpdateStagingCleanResult
            {
                Ok = false,
                Message = "清理暂存更新失败：" + ex.Message,
            };
        }
    }

    public UpdateStagingPruneResult CleanOrphans(string updatesRoot, bool confirmed = false)
    {
        try
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(updatesRoot);
            if (!confirmed)
            {
                return new UpdateStagingPruneResult
                {
                    Ok = false,
                    RequiresConfirmation = true,
                    Message = "清理临时残留需要明确确认；请加 --yes。",
                };
            }

            var root = Path.GetFullPath(_files.ExpandPath(updatesRoot.Trim()));
            if (!Directory.Exists(root))
            {
                return new UpdateStagingPruneResult
                {
                    Ok = true,
                    Message = "暂存目录不存在，无需清理。",
                };
            }

            if (IsReparsePoint(root))
            {
                return new UpdateStagingPruneResult
                {
                    Ok = false,
                    Message = "updates 根目录是重解析点，拒绝清理：" + root,
                };
            }

            using var operationLock = AcquireOperationLock(root, out var lockError);
            if (operationLock is null)
            {
                return new UpdateStagingPruneResult
                {
                    Ok = false,
                    Message = lockError ?? "无法获取暂存操作锁。",
                };
            }

            var candidates = Directory.EnumerateDirectories(root)
                .Where(directory => IsKnownTemporaryDirectory(Path.GetFileName(directory)))
                .ToList();
            if (candidates.Count == 0)
            {
                return new UpdateStagingPruneResult
                {
                    Ok = true,
                    Message = "没有可清理的临时残留。",
                };
            }

            var removed = new List<string>();
            var issues = new List<string>();
            long removedBytes = 0;
            foreach (var candidate in candidates)
            {
                var name = Path.GetFileName(candidate);
                if (!IsInsideDirectory(candidate, root))
                {
                    issues.Add($"{name}：越出 updates 根目录，拒绝清理。");
                    continue;
                }

                if (IsReparsePoint(candidate))
                {
                    issues.Add($"{name}：是重解析点，拒绝清理。");
                    continue;
                }

                if (ContainsReparsePoint(candidate))
                {
                    issues.Add($"{name}：目录树含重解析点，拒绝清理。");
                    continue;
                }

                var bytes = MeasureDirectory(candidate);
                try
                {
                    Directory.Delete(candidate, recursive: true);
                    removed.Add(name);
                    removedBytes += bytes;
                    _log.Info("已清理暂存临时残留：" + candidate);
                }
                catch (Exception ex)
                {
                    issues.Add($"{name}：{ex.Message}");
                }
            }

            return new UpdateStagingPruneResult
            {
                Ok = issues.Count == 0,
                RemovedEntries = removed,
                RemovedBytes = removedBytes,
                Issues = issues,
                Message = issues.Count == 0
                    ? $"已清理 {removed.Count} 项临时残留，共 {removedBytes} bytes。当前程序未改动。"
                    : $"残留清理完成，但有 {issues.Count} 项失败。",
            };
        }
        catch (Exception ex)
        {
            _log.Warn("清理暂存临时残留失败", ex);
            return new UpdateStagingPruneResult
            {
                Ok = false,
                Message = "清理暂存临时残留失败：" + ex.Message,
            };
        }
    }

    internal static string GetOperationLockName(string updatesRoot)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(updatesRoot);
        var normalized = Path.GetFullPath(updatesRoot)
            .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
            .ToUpperInvariant();
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(normalized)))[..16];
        return "Local\\MacLike.UpdateStaging." + hash;
    }

    private StagingOperationLock? AcquireOperationLock(string updatesRoot, out string? error)
    {
        error = null;
        Mutex? mutex = null;
        try
        {
            var name = GetOperationLockName(updatesRoot);
            mutex = new Mutex(false, name);
            try
            {
                if (!mutex.WaitOne(_stagingLockTimeout))
                {
                    error = $"另一个暂存操作正在使用 {updatesRoot}，等待 {_stagingLockTimeout.TotalSeconds:0.###} 秒超时。";
                    mutex.Dispose();
                    mutex = null;
                    return null;
                }

                return new StagingOperationLock(mutex, _log);
            }
            catch (AbandonedMutexException ex)
            {
                // 上一个持有者异常退出时 WaitOne 会把所有权交给当前线程。
                _log.Warn("暂存操作锁的持有者异常退出，已接管：" + name, ex);
                return new StagingOperationLock(mutex!, _log);
            }
        }
        catch (Exception ex)
        {
            mutex?.Dispose();
            error = "无法获取暂存操作锁：" + ex.Message;
            _log.Warn("无法获取暂存操作锁", ex);
            return null;
        }
    }

    private static StagedUpdateInfo ToStagedUpdateInfo(string packageRoot, StagedUpdateInspection inspection)
        => new()
        {
            Version = inspection.Version,
            PackageRoot = packageRoot,
            AppRoot = Path.Combine(packageRoot, "app"),
            AppExists = inspection.AppExists,
            IntegrityOk = inspection.IntegrityOk,
            IntegrityMessage = inspection.IntegrityMessage,
            FileCount = inspection.FileCount,
            TotalSize = inspection.TotalSize,
            StagedAt = inspection.Metadata?.StagedAt,
            ArchiveSha256 = inspection.ArchiveSha256,
            SignatureKeyId = inspection.Metadata?.Signatures?.KeyId,
            SignatureVerified = inspection.Metadata?.Signatures?.Verified == true,
            NewerThanCurrent = inspection.NewerThanCurrent,
            MetadataStatus = inspection.MetadataStatus,
            MetadataSchemaVersion = inspection.MetadataSchemaVersion,
            MetadataOk = inspection.MetadataOk,
            MetadataMessage = inspection.MetadataMessage,
            Issues = inspection.Issues,
        };

    private StagedUpdateInspection InspectStagedUpdate(string packageRoot, string currentVersion)
    {
        var appRoot = Path.Combine(packageRoot, "app");
        var appExists = Directory.Exists(appRoot);
        ReleaseVerifyResult? verify = null;
        ReleaseManifest? manifest = null;
        if (appExists)
        {
            verify = _manifests.VerifyPath(appRoot);
            manifest = verify.Manifest;
            if (manifest is null && _files.FileExists(Path.Combine(appRoot, ReleaseManifestService.ManifestFileName)))
            {
                try
                {
                    manifest = _manifests.Load(Path.Combine(appRoot, ReleaseManifestService.ManifestFileName));
                }
                catch
                {
                    // 清单损坏时仍返回目录信息，不阻断列表。
                }
            }
        }

        var metadataRead = ReadStagingMetadata(packageRoot);
        var version = manifest?.Version.Trim() ?? metadataRead.Metadata?.Version.Trim() ?? Path.GetFileName(packageRoot);
        var newer = manifest is not null && _manifests.Check(manifest, currentVersion).UpdateAvailable;
        var issues = new List<string>();
        if (verify?.Issues is { Count: > 0 })
        {
            issues.AddRange(verify.Issues);
        }

        if (!metadataRead.Ok)
        {
            issues.Add(metadataRead.Message);
        }

        return new StagedUpdateInspection
        {
            Version = version,
            Manifest = manifest,
            AppExists = appExists,
            IntegrityOk = appExists && verify?.Ok == true,
            IntegrityMessage = verify?.Message ?? "暂存目录里没有 app。",
            FileCount = manifest?.Files.Count ?? metadataRead.Metadata?.FileCount ?? 0,
            TotalSize = manifest?.TotalSize ?? metadataRead.Metadata?.TotalSize ?? 0,
            ArchiveSha256 = metadataRead.Metadata?.ArchiveSha256,
            NewerThanCurrent = newer,
            Issues = issues,
            Metadata = metadataRead.Metadata,
            MetadataStatus = metadataRead.Status,
            MetadataSchemaVersion = metadataRead.SchemaVersion,
            MetadataOk = metadataRead.Ok,
            MetadataMessage = metadataRead.Message,
        };
    }

    private StagingMetadataReadResult ReadStagingMetadata(string packageRoot)
    {
        var path = Path.Combine(packageRoot, StagingMetadataFileName);
        if (!_files.FileExists(path))
        {
            return new StagingMetadataReadResult
            {
                Status = UpdateStagingMetadataStatus.Missing,
                Message = "缺少 staging.json，无法核对归档哈希、暂存时间和签名记录。",
                Issues = new[] { "缺少 staging.json 元数据。" },
            };
        }

        string json;
        try
        {
            json = _files.ReadAllText(path);
        }
        catch (Exception ex)
        {
            return CorruptMetadata(0, "staging.json 无法读取：" + ex.Message);
        }

        StagingMetadata? metadata;
        try
        {
            metadata = JsonSerializer.Deserialize<StagingMetadata>(json, JsonOptions);
        }
        catch (Exception)
        {
            return CorruptMetadata(0, "staging.json 无法解析：JSON 格式无效。");
        }

        if (metadata is null)
        {
            return CorruptMetadata(0, "staging.json 内容为空。");
        }

        if (metadata.SchemaVersion < 0)
        {
            return CorruptMetadata(metadata.SchemaVersion, "staging.json schemaVersion 不能为负数。");
        }

        if (metadata.SchemaVersion > CurrentStagingSchemaVersion)
        {
            return new StagingMetadataReadResult
            {
                Status = UpdateStagingMetadataStatus.Unsupported,
                SchemaVersion = metadata.SchemaVersion,
                Message = $"staging.json schema v{metadata.SchemaVersion} 高于当前支持的 v{CurrentStagingSchemaVersion}，拒绝按未知格式读取。",
                Issues = new[]
                {
                    $"staging.json schema v{metadata.SchemaVersion} 不受支持（当前最高 v{CurrentStagingSchemaVersion}）。",
                },
            };
        }

        var errors = ValidateStagingMetadata(metadata, Path.GetFileName(packageRoot));
        if (errors.Count > 0)
        {
            return CorruptMetadata(
                metadata.SchemaVersion,
                "staging.json 字段无效：" + string.Join("；", errors));
        }

        var legacy = metadata.SchemaVersion == 0;
        return new StagingMetadataReadResult
        {
            Status = legacy ? UpdateStagingMetadataStatus.Legacy : UpdateStagingMetadataStatus.Valid,
            SchemaVersion = metadata.SchemaVersion,
            Metadata = metadata,
            Message = legacy
                ? "staging.json 没有 schemaVersion，已按旧版兼容读取。"
                : $"staging.json schema v{metadata.SchemaVersion} 有效。",
        };
    }

    private static StagingMetadataReadResult CorruptMetadata(int schemaVersion, string message)
        => new()
        {
            Status = UpdateStagingMetadataStatus.Corrupt,
            SchemaVersion = schemaVersion,
            Message = message,
            Issues = new[] { message },
        };

    private static List<string> ValidateStagingMetadata(StagingMetadata metadata, string directoryVersion)
    {
        var errors = new List<string>();
        if (string.IsNullOrWhiteSpace(metadata.Product))
        {
            errors.Add("product 为空");
        }

        if (string.IsNullOrWhiteSpace(metadata.Version) ||
            !Version.TryParse(metadata.Version, out _) ||
            !IsSafeVersionDirectory(metadata.Version.Trim()))
        {
            errors.Add("version 不是安全的版本号");
        }
        else if (!string.Equals(metadata.Version.Trim(), directoryVersion, StringComparison.OrdinalIgnoreCase))
        {
            errors.Add($"version {metadata.Version.Trim()} 与目录 {directoryVersion} 不一致");
        }

        if (string.IsNullOrWhiteSpace(metadata.ArchiveName))
        {
            errors.Add("archiveName 为空");
        }

        if (!IsSha256Hex(metadata.ArchiveSha256))
        {
            errors.Add("archiveSha256 不是 64 位十六进制");
        }

        if (metadata.FileCount < 0)
        {
            errors.Add("fileCount 不能为负数");
        }

        if (metadata.TotalSize < 0)
        {
            errors.Add("totalSize 不能为负数");
        }

        if (metadata.StagedAt == default)
        {
            errors.Add("stagedAt 缺失或无效");
        }

        if (metadata.Signatures is { } signature &&
            (string.IsNullOrWhiteSpace(signature.KeyId) || string.IsNullOrWhiteSpace(signature.Algorithm)))
        {
            errors.Add("signatures.keyId/algorithm 为空");
        }

        return errors;
    }

    private static bool IsSha256Hex(string value)
    {
        if (value.Length != 64)
        {
            return false;
        }

        return value.All(char.IsAsciiHexDigit);
    }

    private static bool IsStagingDirectory(string packageRoot)
        => File.Exists(Path.Combine(packageRoot, StagingMetadataFileName)) ||
           File.Exists(Path.Combine(packageRoot, "app", ReleaseManifestService.ManifestFileName));

    private static int CompareVersions(string left, string right)
    {
        var leftValid = Version.TryParse(left, out var leftVersion);
        var rightValid = Version.TryParse(right, out var rightVersion);
        if (leftValid && rightValid)
        {
            return leftVersion!.CompareTo(rightVersion);
        }

        if (leftValid)
        {
            return 1;
        }

        return rightValid ? -1 : StringComparer.OrdinalIgnoreCase.Compare(left, right);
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
            throw new InvalidDataException($"zip 条目超过 {MaxArchiveEntries} 个，拒绝暂存。");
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
                throw new InvalidDataException($"zip 解压后超过 {MaxArchiveUncompressedBytes / 1024 / 1024} MB，拒绝暂存。");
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

    private static bool IsSafeVersionDirectory(string version)
    {
        if (version.Length > 64 ||
            version.Contains("..", StringComparison.Ordinal) ||
            version.Contains('/') ||
            version.Contains('\\') ||
            version.Contains(':') ||
            Path.IsPathRooted(version))
        {
            return false;
        }

        return version.All(c => char.IsLetterOrDigit(c) || c == '.' || c == '-' || c == '_');
    }

    private static bool IsVersionDirectoryName(string name)
        => Version.TryParse(name, out _) && IsSafeVersionDirectory(name);

    private static bool IsInsideDirectory(string path, string root)
    {
        var full = Path.GetFullPath(path);
        var rootWithSeparator = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
            + Path.DirectorySeparatorChar;
        return full.StartsWith(rootWithSeparator, StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsKnownTemporaryDirectory(string name)
    {
        foreach (var prefix in TemporaryDirectoryPrefixes)
        {
            if (!name.StartsWith(prefix, StringComparison.Ordinal))
            {
                continue;
            }

            var suffix = name[prefix.Length..];
            return suffix.Length == 32 && suffix.All(char.IsAsciiHexDigit);
        }

        return false;
    }

    private static bool IsReparsePoint(string path)
    {
        try
        {
            return (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0;
        }
        catch
        {
            // 无法确认属性时按不安全处理，避免清理跟随未知链接。
            return true;
        }
    }

    private static bool ContainsReparsePoint(string root)
    {
        if (IsReparsePoint(root))
        {
            return true;
        }

        try
        {
            foreach (var entry in Directory.EnumerateFileSystemEntries(root))
            {
                var attributes = File.GetAttributes(entry);
                if ((attributes & FileAttributes.ReparsePoint) != 0)
                {
                    return true;
                }

                if ((attributes & FileAttributes.Directory) != 0 && ContainsReparsePoint(entry))
                {
                    return true;
                }
            }
        }
        catch
        {
            return true;
        }

        return false;
    }

    private static long MeasureDirectory(string path)
    {
        try
        {
            return Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories)
                .Sum(file => new FileInfo(file).Length);
        }
        catch
        {
            return 0;
        }
    }

    private static string HashFile(string path)
    {
        using var stream = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(stream));
    }

    private static UpdateStagingResult Failed(
        string message,
        IReadOnlyList<string>? issues = null,
        ReleaseSignatureCheck? signatureCheck = null,
        bool requiresOverwriteConfirmation = false)
        => new()
        {
            Ok = false,
            Message = message,
            Issues = issues ?? Array.Empty<string>(),
            SignatureCheck = signatureCheck,
            RequiresOverwriteConfirmation = requiresOverwriteConfirmation,
        };

    private static void TryDeleteTree(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        try
        {
            if (Directory.Exists(path))
            {
                Directory.Delete(path, recursive: true);
            }
        }
        catch
        {
            // 清理失败不应掩盖暂存结果。
        }
    }

    private sealed class StagingOperationLock : IDisposable
    {
        private readonly Mutex _mutex;
        private readonly ILogService _log;
        private int _disposed;

        public StagingOperationLock(Mutex mutex, ILogService log)
        {
            _mutex = mutex;
            _log = log;
        }

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0)
            {
                return;
            }

            try
            {
                _mutex.ReleaseMutex();
            }
            catch (Exception ex)
            {
                _log.Warn("释放暂存操作锁失败", ex);
            }
            finally
            {
                _mutex.Dispose();
            }
        }
    }

    private sealed class StagedUpdateInspection
    {
        public required string Version { get; init; }

        public ReleaseManifest? Manifest { get; init; }

        public required bool AppExists { get; init; }

        public required bool IntegrityOk { get; init; }

        public required string IntegrityMessage { get; init; }

        public int FileCount { get; init; }

        public long TotalSize { get; init; }

        public string? ArchiveSha256 { get; init; }

        public bool NewerThanCurrent { get; init; }

        public StagingMetadata? Metadata { get; init; }

        public UpdateStagingMetadataStatus MetadataStatus { get; init; }

        public int MetadataSchemaVersion { get; init; }

        public bool MetadataOk { get; init; }

        public string MetadataMessage { get; init; } = string.Empty;

        public IReadOnlyList<string> Issues { get; init; } = Array.Empty<string>();
    }

    private sealed class StagingMetadataReadResult
    {
        public required UpdateStagingMetadataStatus Status { get; init; }

        public int SchemaVersion { get; init; }

        public StagingMetadata? Metadata { get; init; }

        public required string Message { get; init; }

        public IReadOnlyList<string> Issues { get; init; } = Array.Empty<string>();

        public bool Ok => Status is UpdateStagingMetadataStatus.Valid or UpdateStagingMetadataStatus.Legacy;
    }

    private sealed class StagingMetadata
    {
        public int SchemaVersion { get; init; }

        public required string Product { get; init; }

        public required string Version { get; init; }

        public required string ArchiveName { get; init; }

        public required string ArchiveSha256 { get; init; }

        public required int FileCount { get; init; }

        public required long TotalSize { get; init; }

        public required DateTimeOffset StagedAt { get; init; }

        public StagingSignatureMetadata? Signatures { get; init; }
    }

    private sealed class StagingSignatureMetadata
    {
        public required string KeyId { get; init; }

        public required string Algorithm { get; init; }

        public required bool Verified { get; init; }

        public string? PublicKeyFingerprint { get; init; }
    }
}
