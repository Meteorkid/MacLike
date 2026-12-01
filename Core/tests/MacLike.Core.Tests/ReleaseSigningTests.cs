using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using MacLike.Core.Application.Release;
using MacLike.Core.Tests.Fakes;
using Xunit;

namespace MacLike.Core.Tests;

public sealed class ReleaseSigningTests
{
    [Fact]
    public void SignAndVerify_RoundtripsWithPackageOutsidePublicKey()
    {
        using var temp = new TempDir();
        var root = CreateRelease(temp.Path);
        var (privateKey, publicKey) = WriteKeyPair(temp.Path);
        var service = NewManifestService();
        var signing = NewSigningService();
        var manifest = service.Create(root, "1.12.0");

        var signed = signing.Sign(manifest, privateKey, "release-test");
        service.Write(root, signed);
        var loaded = service.Load(Path.Combine(root, ReleaseManifestService.ManifestFileName));

        Assert.NotNull(loaded.Signature);
        Assert.Equal("release-test", loaded.Signature!.KeyId);
        Assert.True(signing.Verify(loaded, publicKey).Ok);
        Assert.True(service.VerifyPath(root).Ok);
    }

    [Fact]
    public void Verify_FailsWhenSignedManifestWasEdited()
    {
        using var temp = new TempDir();
        var root = CreateRelease(temp.Path);
        var (privateKey, publicKey) = WriteKeyPair(temp.Path);
        var service = NewManifestService();
        var signing = NewSigningService();
        var manifest = service.Create(root, "1.12.0");
        var signed = signing.Sign(manifest, privateKey, "release-test");

        var tampered = new ReleaseManifest
        {
            Product = signed.Product,
            Version = "9.9.9",
            Channel = signed.Channel,
            GeneratedAt = signed.GeneratedAt,
            TotalSize = signed.TotalSize,
            Files = signed.Files,
            Signature = signed.Signature,
        };

        Assert.False(signing.Verify(tampered, publicKey).Ok);
    }

    [Fact]
    public void Verify_FailsWithWrongPublicKey()
    {
        using var temp = new TempDir();
        var root = CreateRelease(temp.Path);
        var (privateKey, _) = WriteKeyPair(temp.Path, "a");
        var (_, otherPublicKey) = WriteKeyPair(temp.Path, "b");
        var service = NewManifestService();
        var signing = NewSigningService();
        var manifest = service.Create(root, "1.12.0");
        var signed = signing.Sign(manifest, privateKey, "release-test");

        Assert.False(signing.Verify(signed, otherPublicKey).Ok);
    }

    [Fact]
    public void Verify_FailsWhenManifestIsUnsigned()
    {
        using var temp = new TempDir();
        var root = CreateRelease(temp.Path);
        var (_, publicKey) = WriteKeyPair(temp.Path);
        var service = NewManifestService();
        var signing = NewSigningService();
        var manifest = service.Create(root, "1.12.0");

        var check = signing.Verify(manifest, publicKey);

        Assert.False(check.Ok);
        Assert.Contains("没有 signature", check.Message);
    }

    [Fact]
    public void CanonicalBytes_AreIndependentOfFileOrder()
    {
        using var temp = new TempDir();
        var root = CreateRelease(temp.Path);
        var (privateKey, publicKey) = WriteKeyPair(temp.Path);
        var service = NewManifestService();
        var signing = NewSigningService();
        var manifest = service.Create(root, "1.12.0");
        manifest.Files.Add(new ReleaseFileInfo { Path = "z.txt", Size = 1, Sha256 = new string('A', 64) });
        manifest.Files.Add(new ReleaseFileInfo { Path = "a.txt", Size = 1, Sha256 = new string('B', 64) });
        var signed = signing.Sign(manifest, privateKey, "release-test");
        var reordered = new ReleaseManifest
        {
            Product = signed.Product,
            Version = signed.Version,
            Channel = signed.Channel,
            GeneratedAt = signed.GeneratedAt,
            TotalSize = signed.TotalSize,
            Files = signed.Files.OrderByDescending(f => f.Path, StringComparer.Ordinal).ToList(),
            Signature = signed.Signature,
        };

        var check = signing.Verify(reordered, publicKey);

        Assert.True(check.Ok, check.Message);
    }

    [Fact]
    public void UnsignedManifest_OmitsSignatureField()
    {
        using var temp = new TempDir();
        var root = CreateRelease(temp.Path);
        var service = NewManifestService();
        var manifest = service.Create(root, "1.12.0");
        service.Write(root, manifest);

        var json = File.ReadAllText(Path.Combine(root, ReleaseManifestService.ManifestFileName));

        Assert.DoesNotContain("\"signature\"", json);
    }

    [Fact]
    public void SignArchive_RoundtripsFromZipAndVerifies()
    {
        using var temp = new TempDir();
        var root = CreateRelease(temp.Path);
        var (privateKey, publicKey) = WriteKeyPair(temp.Path);
        var service = NewManifestService();
        var signing = NewSigningService();
        var signer = new ReleaseArchiveSigner(service, signing, new RealDiskFileSystem(), new FakeLog());
        var manifest = service.Create(root, "1.13.0");
        service.Write(root, manifest);
        var archivePath = Path.Combine(temp.Path, "pack.zip");
        ZipFile.CreateFromDirectory(root, archivePath, CompressionLevel.Optimal, includeBaseDirectory: true);

        var result = signer.Sign(
            archivePath,
            privateKey,
            "zip-test",
            outputPath: Path.Combine(temp.Path, "signed.zip"));

        Assert.True(File.Exists(result.OutputArchivePath));
        var verify = service.VerifyPath(result.OutputArchivePath);
        Assert.True(verify.Ok, verify.Message);
        Assert.NotNull(verify.Manifest);
        var check = signing.Verify(verify.Manifest!, publicKey);
        Assert.True(check.Ok, check.Message);
    }

    [Fact]
    public void SignArchive_RejectsZipWithExtraFile()
    {
        using var temp = new TempDir();
        var root = CreateRelease(temp.Path);
        var (privateKey, _) = WriteKeyPair(temp.Path);
        var service = NewManifestService();
        var signing = NewSigningService();
        var signer = new ReleaseArchiveSigner(service, signing, new RealDiskFileSystem(), new FakeLog());
        var manifest = service.Create(root, "1.13.0");
        service.Write(root, manifest);
        File.WriteAllText(Path.Combine(root, "injected.txt"), "not in manifest");
        var archivePath = Path.Combine(temp.Path, "bad.zip");
        ZipFile.CreateFromDirectory(root, archivePath, CompressionLevel.Optimal, includeBaseDirectory: false);

        Assert.Throws<InvalidDataException>(() => signer.Sign(archivePath, privateKey, "zip-test"));
    }

    [Fact]
    public void GenerateKeyPair_WritesPemAndReportsMatchingFingerprint()
    {
        using var temp = new TempDir();
        var root = CreateRelease(temp.Path);
        var service = NewManifestService();
        var signing = NewSigningService();
        var keys = Path.Combine(temp.Path, "keys");

        var pair = signing.GenerateKeyPair(keys, "keygen-test");

        Assert.True(File.Exists(pair.PrivateKeyPath));
        Assert.True(File.Exists(pair.PublicKeyPath));
        Assert.Equal(3072, pair.KeySize);
        Assert.Equal(pair.PublicKeyFingerprint, signing.ComputePublicKeyFingerprint(pair.PublicKeyPath));
        var signed = signing.Sign(service.Create(root, "1.14.0"), pair.PrivateKeyPath, pair.KeyId);
        var check = signing.Verify(signed, pair.PublicKeyPath);
        Assert.True(check.Ok, check.Message);
        Assert.Equal(pair.PublicKeyFingerprint, check.PublicKeyFingerprint);
    }

    [Fact]
    public void GenerateKeyPair_RefusesOverwriteWithoutConfirmation()
    {
        using var temp = new TempDir();
        var signing = NewSigningService();
        var keys = Path.Combine(temp.Path, "keys");
        signing.GenerateKeyPair(keys, "first");

        Assert.Throws<IOException>(() => signing.GenerateKeyPair(keys, "second"));
    }

    [Fact]
    public void VerifyTrustedDirectory_TriesKeysAndAcceptsMatchingSignature()
    {
        using var temp = new TempDir();
        var root = CreateRelease(temp.Path);
        var service = NewManifestService();
        var signing = NewSigningService();
        var first = signing.GenerateKeyPair(Path.Combine(temp.Path, "first"), "first");
        var second = signing.GenerateKeyPair(Path.Combine(temp.Path, "second"), "second");
        var signed = signing.Sign(service.Create(root, "1.14.0"), second.PrivateKeyPath, second.KeyId);

        var trusted = Path.Combine(temp.Path, "trusted");
        Directory.CreateDirectory(trusted);
        File.Copy(first.PublicKeyPath, Path.Combine(trusted, "a-old.pem"));
        File.Copy(second.PublicKeyPath, Path.Combine(trusted, "b-new.pem"));

        var check = signing.VerifyTrusted(signed, trusted);
        Assert.True(check.Ok, check.Message);
        Assert.Equal(second.PublicKeyFingerprint, check.PublicKeyFingerprint);
    }

    [Fact]
    public void Verify_FingerprintMismatchRejectsOtherwiseValidSignature()
    {
        using var temp = new TempDir();
        var root = CreateRelease(temp.Path);
        var service = NewManifestService();
        var signing = NewSigningService();
        var signer = signing.GenerateKeyPair(Path.Combine(temp.Path, "signer"), "signer");
        var other = signing.GenerateKeyPair(Path.Combine(temp.Path, "other"), "other");
        var signed = signing.Sign(service.Create(root, "1.14.0"), signer.PrivateKeyPath, signer.KeyId);

        var check = signing.Verify(signed, signer.PublicKeyPath, other.PublicKeyFingerprint);
        Assert.False(check.Ok);
        Assert.Contains("指纹不匹配", check.Message);
        Assert.Equal(signer.PublicKeyFingerprint, check.PublicKeyFingerprint);
    }

    private static string CreateRelease(string tempRoot)
    {
        var root = Path.Combine(tempRoot, "dist");
        Directory.CreateDirectory(root);
        File.WriteAllText(Path.Combine(root, "app.exe"), "binary");
        return root;
    }

    private static (string PrivateKey, string PublicKey) WriteKeyPair(string root, string suffix = "key")
    {
        using var rsa = RSA.Create(2048);
        var privatePath = Path.Combine(root, suffix + "-private.pem");
        var publicPath = Path.Combine(root, suffix + "-public.pem");
        File.WriteAllText(privatePath, rsa.ExportPkcs8PrivateKeyPem());
        File.WriteAllText(publicPath, rsa.ExportSubjectPublicKeyInfoPem());
        return (privatePath, publicPath);
    }

    private static ReleaseManifestService NewManifestService()
        => new(new RealDiskFileSystem(), new FakeLog());

    private static ReleaseSigningService NewSigningService()
        => new(new RealDiskFileSystem(), new FakeLog());

    private sealed class TempDir : IDisposable
    {
        public TempDir()
        {
            Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "MacLike-sign-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path);
        }

        public string Path { get; }

        public void Dispose()
        {
            try
            {
                Directory.Delete(Path, true);
            }
            catch
            {
                // 测试清理失败不应掩盖断言结果。
            }
        }
    }
}
