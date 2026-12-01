using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using MacLike.Core.Application.Release;
using MacLike.Core.Tests.Fakes;
using Xunit;

namespace MacLike.Core.Tests;

public sealed class ReleaseManifestTests
{
    [Fact]
    public void CreateWriteVerifyDirectory_Roundtrips()
    {
        using var temp = new TempDir();
        var root = Path.Combine(temp.Path, "dist");
        Directory.CreateDirectory(Path.Combine(root, "docs"));
        File.WriteAllText(Path.Combine(root, "MacLikeCore.exe"), "binary");
        File.WriteAllText(Path.Combine(root, "docs", "architecture.md"), "# architecture");
        var service = NewService();

        var manifest = service.Create(root, "1.11.0");
        service.Write(root, manifest);
        var verify = service.VerifyPath(root);

        Assert.True(verify.Ok, verify.Message);
        Assert.Equal(2, manifest.Files.Count);
        Assert.True(File.Exists(Path.Combine(root, ReleaseManifestService.ManifestFileName)));
    }

    [Fact]
    public void VerifyDirectory_DetectsHashMismatch()
    {
        using var temp = new TempDir();
        var root = Path.Combine(temp.Path, "dist");
        Directory.CreateDirectory(root);
        var exe = Path.Combine(root, "MacLikeCore.exe");
        File.WriteAllText(exe, "before");
        var service = NewService();
        var manifest = service.Create(root, "1.11.0");
        service.Write(root, manifest);
        File.WriteAllText(exe, "after!");

        var verify = service.VerifyDirectory(root, manifest);

        Assert.False(verify.Ok);
        Assert.Contains(verify.Issues, issue => issue.Contains("SHA256", StringComparison.Ordinal));
    }

    [Fact]
    public void VerifyDirectory_DetectsUnexpectedFile()
    {
        using var temp = new TempDir();
        var root = Path.Combine(temp.Path, "dist");
        Directory.CreateDirectory(root);
        File.WriteAllText(Path.Combine(root, "app.exe"), "app");
        var service = NewService();
        var manifest = service.Create(root, "1.11.0");
        service.Write(root, manifest);
        File.WriteAllText(Path.Combine(root, "injected.dll"), "evil");

        var verify = service.VerifyPath(root);

        Assert.False(verify.Ok);
        Assert.Contains(verify.Issues, issue => issue.Contains("injected.dll", StringComparison.Ordinal));
    }

    [Fact]
    public void VerifyArchive_AcceptsTopFolderPackage()
    {
        using var temp = new TempDir();
        var packageRoot = Path.Combine(temp.Path, "MacLike-Core-v1.11");
        Directory.CreateDirectory(Path.Combine(packageRoot, "docs"));
        File.WriteAllText(Path.Combine(packageRoot, "MacLikeCore.exe"), "binary");
        File.WriteAllText(Path.Combine(packageRoot, "docs", "README.md"), "readme");
        var service = NewService();
        var manifest = service.Create(packageRoot, "1.11.0");
        service.Write(packageRoot, manifest);
        var zip = Path.Combine(temp.Path, "package.zip");
        ZipFile.CreateFromDirectory(packageRoot, zip, CompressionLevel.Optimal, true);

        var verify = service.VerifyPath(zip);

        Assert.True(verify.Ok, string.Join("；", verify.Issues));
        Assert.Equal("1.11.0", verify.Manifest?.Version);
    }

    [Fact]
    public void VerifyArchive_RejectsTraversalEntry()
    {
        using var temp = new TempDir();
        var packageRoot = Path.Combine(temp.Path, "pkg");
        Directory.CreateDirectory(packageRoot);
        File.WriteAllText(Path.Combine(packageRoot, "app.txt"), "ok");
        var service = NewService();
        var manifest = service.Create(packageRoot, "1.11.0");
        service.Write(packageRoot, manifest);
        var zip = Path.Combine(temp.Path, "package.zip");
        ZipFile.CreateFromDirectory(packageRoot, zip, CompressionLevel.Optimal, true);

        using (var archive = new ZipArchive(File.Open(zip, FileMode.Open), ZipArchiveMode.Update))
        {
            var entry = archive.CreateEntry("../evil.txt");
            using var writer = new StreamWriter(entry.Open(), Encoding.UTF8);
            writer.Write("evil");
        }

        var verify = service.VerifyPath(zip);

        Assert.False(verify.Ok);
        Assert.Contains(verify.Issues, issue => issue.Contains("不安全路径", StringComparison.Ordinal));
    }

    [Fact]
    public void CheckForUpdate_ComparesVersions()
    {
        using var temp = new TempDir();
        var root = Path.Combine(temp.Path, "dist");
        Directory.CreateDirectory(root);
        File.WriteAllText(Path.Combine(root, "app.exe"), "app");
        var service = NewService();
        var manifest = service.Create(root, "9.9.9");

        var check = service.Check(manifest, "1.11.0");

        Assert.True(check.UpdateAvailable);
        Assert.Equal("update-available", check.Status);
        Assert.Contains("9.9.9", check.Message);
    }

    [Fact]
    public void Write_RejectsDuplicateManifestPaths()
    {
        using var temp = new TempDir();
        var root = Path.Combine(temp.Path, "dist");
        Directory.CreateDirectory(root);
        File.WriteAllText(Path.Combine(root, "app.exe"), "app");
        var service = NewService();
        var manifest = service.Create(root, "1.11.0");
        manifest.Files.Add(manifest.Files[0]);

        Assert.Throws<InvalidDataException>(() => service.Write(root, manifest));
    }

    private static ReleaseManifestService NewService()
        => new(new RealDiskFileSystem(), new FakeLog());

    private sealed class TempDir : IDisposable
    {
        public TempDir()
        {
            Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "MacLike-release-" + Guid.NewGuid().ToString("N"));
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
