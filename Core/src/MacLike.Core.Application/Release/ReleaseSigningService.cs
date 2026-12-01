using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using MacLike.Core.Application.Abstractions;

namespace MacLike.Core.Application.Release;

public sealed class ReleaseSignatureCheck
{
    public required bool Ok { get; init; }

    public required string Message { get; init; }

    public string? KeyId { get; init; }

    public string? PublicKeyFingerprint { get; init; }
}

public sealed class ReleaseKeyPair
{
    public required string KeyId { get; init; }

    public required string PrivateKeyPath { get; init; }

    public required string PublicKeyPath { get; init; }

    public required string PublicKeyFingerprint { get; init; }

    public required int KeySize { get; init; }
}

/// <summary>
/// release.json 的包外签名：私钥只在签名侧使用，公钥由调用方从包外提供。
/// 签名覆盖 release.json 的规范化内容（不含 signature 字段），不是覆盖整个 zip。
/// </summary>
public sealed class ReleaseSigningService
{
    public const string AlgorithmName = "RSA-PSS-SHA256";

    private static readonly JsonSerializerOptions CanonicalOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = false,
    };

    private readonly IFileSystem _files;
    private readonly ILogService _log;

    public ReleaseSigningService(IFileSystem files, ILogService log)
    {
        _files = files ?? throw new ArgumentNullException(nameof(files));
        _log = log ?? throw new ArgumentNullException(nameof(log));
    }

    public static byte[] CanonicalBytes(ReleaseManifest manifest)
    {
        var payload = new
        {
            Product = manifest.Product,
            Version = manifest.Version,
            Channel = manifest.Channel,
            GeneratedAt = manifest.GeneratedAt.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss.fffffff'Z'", CultureInfo.InvariantCulture),
            TotalSize = manifest.TotalSize,
            Files = manifest.Files
                .OrderBy(f => f.Path, StringComparer.Ordinal)
                .Select(f => new { Path = f.Path, Size = f.Size, Sha256 = f.Sha256 })
                .ToList(),
        };
        return JsonSerializer.SerializeToUtf8Bytes(payload, CanonicalOptions);
    }

    public static string FingerprintPublicKey(byte[] subjectPublicKeyInfo)
    {
        ArgumentNullException.ThrowIfNull(subjectPublicKeyInfo);
        var hash = SHA256.HashData(subjectPublicKeyInfo);
        var hex = Convert.ToHexString(hash);
        return string.Join(":", Enumerable.Range(0, hex.Length / 2).Select(i => hex.Substring(i * 2, 2)));
    }

    public string ComputePublicKeyFingerprint(string publicKeyPath)
    {
        if (!_files.FileExists(publicKeyPath))
        {
            throw new FileNotFoundException("找不到验签公钥：" + publicKeyPath, publicKeyPath);
        }

        using var rsa = RSA.Create();
        rsa.ImportFromPem(_files.ReadAllText(publicKeyPath));
        return FingerprintPublicKey(rsa.ExportSubjectPublicKeyInfo());
    }

    public ReleaseKeyPair GenerateKeyPair(string outputDirectory, string keyId, bool overwrite = false)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(outputDirectory);
        ArgumentException.ThrowIfNullOrWhiteSpace(keyId);

        var directory = outputDirectory.Trim();
        _files.EnsureDirectory(directory);
        var privatePath = Path.Combine(directory, "release-private.pem");
        var publicPath = Path.Combine(directory, "release-public.pem");
        if (!overwrite && (_files.FileExists(privatePath) || _files.FileExists(publicPath)))
        {
            throw new IOException("密钥文件已存在：" + directory + "；确认覆盖请加 --yes。");
        }

        using var rsa = RSA.Create(3072);
        var privatePem = rsa.ExportPkcs8PrivateKeyPem();
        var publicPem = rsa.ExportSubjectPublicKeyInfoPem();
        var fingerprint = FingerprintPublicKey(rsa.ExportSubjectPublicKeyInfo());
        _files.WriteAllText(privatePath, privatePem);
        _files.WriteAllText(publicPath, publicPem);
        _log.Info($"已生成发布签名密钥：{directory}（{keyId}，RSA-3072，指纹 {fingerprint}）");
        return new ReleaseKeyPair
        {
            KeyId = keyId.Trim(),
            PrivateKeyPath = privatePath,
            PublicKeyPath = publicPath,
            PublicKeyFingerprint = fingerprint,
            KeySize = rsa.KeySize,
        };
    }

    public ReleaseManifest Sign(ReleaseManifest manifest, string privateKeyPath, string keyId)
    {
        if (!_files.FileExists(privateKeyPath))
        {
            throw new FileNotFoundException("找不到签名私钥：" + privateKeyPath, privateKeyPath);
        }

        if (string.IsNullOrWhiteSpace(keyId))
        {
            throw new ArgumentException("keyId 不能为空", nameof(keyId));
        }

        using var rsa = RSA.Create();
        rsa.ImportFromPem(_files.ReadAllText(privateKeyPath));
        if (rsa.KeySize < 2048)
        {
            throw new InvalidDataException("RSA 私钥至少需要 2048 位，当前为 " + rsa.KeySize + " 位。");
        }

        var signature = Convert.ToBase64String(
            rsa.SignData(CanonicalBytes(manifest), HashAlgorithmName.SHA256, RSASignaturePadding.Pss));

        return new ReleaseManifest
        {
            Product = manifest.Product,
            Version = manifest.Version,
            Channel = manifest.Channel,
            GeneratedAt = manifest.GeneratedAt,
            TotalSize = manifest.TotalSize,
            Files = manifest.Files,
            Signature = new ReleaseSignature
            {
                Algorithm = AlgorithmName,
                KeyId = keyId.Trim(),
                Value = signature,
            },
        };
    }

    public ReleaseSignatureCheck Verify(ReleaseManifest manifest, string publicKeyPath, string? expectedFingerprint = null)
    {
        if (manifest.Signature is null)
        {
            return Failed("清单没有 signature 字段，未签名。");
        }

        if (!string.Equals(manifest.Signature.Algorithm, AlgorithmName, StringComparison.OrdinalIgnoreCase))
        {
            return Failed("不支持的签名算法：" + manifest.Signature.Algorithm);
        }

        if (!_files.FileExists(publicKeyPath))
        {
            return Failed("找不到验签公钥：" + publicKeyPath);
        }

        try
        {
            using var rsa = RSA.Create();
            rsa.ImportFromPem(_files.ReadAllText(publicKeyPath));
            if (rsa.KeySize < 2048)
            {
                return Failed("RSA 公钥至少需要 2048 位，当前为 " + rsa.KeySize + " 位。", manifest.Signature.KeyId);
            }

            var fingerprint = FingerprintPublicKey(rsa.ExportSubjectPublicKeyInfo());
            var expected = NormalizeFingerprint(expectedFingerprint);
            if (expected is not null && !string.Equals(expected, fingerprint, StringComparison.OrdinalIgnoreCase))
            {
                return Failed(
                    $"公钥指纹不匹配：期望 {expected}，实际 {fingerprint}。",
                    manifest.Signature.KeyId,
                    fingerprint);
            }

            var valid = rsa.VerifyData(
                CanonicalBytes(manifest),
                Convert.FromBase64String(manifest.Signature.Value),
                HashAlgorithmName.SHA256,
                RSASignaturePadding.Pss);
            return valid
                ? new ReleaseSignatureCheck
                {
                    Ok = true,
                    KeyId = manifest.Signature.KeyId,
                    PublicKeyFingerprint = fingerprint,
                    Message = $"签名有效（{manifest.Signature.KeyId}，{AlgorithmName}）。",
                }
                : Failed("签名无效：清单内容与外置私钥不匹配。", manifest.Signature.KeyId, fingerprint);
        }
        catch (Exception ex)
        {
            _log.Warn("release.json 验签失败", ex);
            return Failed("验签失败：" + ex.Message, manifest.Signature.KeyId);
        }
    }

    public ReleaseSignatureCheck VerifyTrusted(
        ReleaseManifest manifest,
        string publicKeyPath,
        string? expectedFingerprint = null)
    {
        if (manifest.Signature is null)
        {
            return Failed("清单没有 signature 字段，未签名。");
        }

        if (!_files.DirectoryExists(publicKeyPath))
        {
            return Verify(manifest, publicKeyPath, expectedFingerprint);
        }

        var keys = _files.EnumerateFiles(publicKeyPath, "*.pem", recursive: false)
            .OrderBy(f => f, StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (keys.Count == 0)
        {
            return Failed("信任公钥目录中没有 .pem 文件：" + publicKeyPath, manifest.Signature.KeyId);
        }

        string? firstFailure = null;
        foreach (var key in keys)
        {
            var check = Verify(manifest, key, expectedFingerprint);
            if (check.Ok)
            {
                return check;
            }

            firstFailure ??= check.Message;
        }

        return Failed(
            $"信任目录中的 {keys.Count} 个公钥都无法验证签名；首个错误：{firstFailure}",
            manifest.Signature.KeyId);
    }

    private static string? NormalizeFingerprint(string? fingerprint)
    {
        if (string.IsNullOrWhiteSpace(fingerprint))
        {
            return null;
        }

        var hex = new string(fingerprint.Where(Uri.IsHexDigit).ToArray()).ToUpperInvariant();
        if (hex.Length != 64)
        {
            throw new ArgumentException("公钥指纹必须是 64 位十六进制 SHA256。", nameof(fingerprint));
        }

        return string.Join(":", Enumerable.Range(0, 32).Select(i => hex.Substring(i * 2, 2)));
    }

    private static ReleaseSignatureCheck Failed(string message, string? keyId = null, string? publicKeyFingerprint = null)
        => new()
        {
            Ok = false,
            Message = message,
            KeyId = keyId,
            PublicKeyFingerprint = publicKeyFingerprint,
        };
}
