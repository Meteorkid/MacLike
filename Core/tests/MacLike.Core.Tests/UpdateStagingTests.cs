using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MacLike.Core.Application.Release;
using MacLike.Core.Tests.Fakes;
using Xunit;

namespace MacLike.Core.Tests;

public sealed class UpdateStagingTests
{
    [Fact]
    public void Stage_ExtractsNewerVerifiedPackageUnderUpdates()
    {
        using var temp = new TempDir();
        var (packageRoot, archivePath) = CreateArchive(temp.Path, "1.19.1");
        var staging = NewStagingService();

        var result = staging.Stage(archivePath, "1.19.0", Path.Combine(temp.Path, "updates"));

        Assert.True(result.Ok, result.Message);
        Assert.Equal("1.19.1", result.Version);
        Assert.Equal(2, result.FileCount);
        Assert.NotNull(result.StagingRoot);
        Assert.True(File.Exists(Path.Combine(result.StagingRoot!, "MacLikeCore.exe")));
        Assert.True(File.Exists(Path.Combine(result.StagingRoot!, "docs", "architecture.md")));
        Assert.True(File.Exists(Path.Combine(result.StagingRoot!, ReleaseManifestService.ManifestFileName)));
        Assert.True(File.Exists(Path.Combine(result.StagingRoot!, "..", UpdateStagingService.StagingMetadataFileName)));
        Assert.True(Directory.Exists(packageRoot));
        Assert.Equal("binary", File.ReadAllText(Path.Combine(packageRoot, "MacLikeCore.exe")));
        var metadata = File.ReadAllText(Path.Combine(result.StagingRoot!, "..", UpdateStagingService.StagingMetadataFileName));
        Assert.Contains("\"schemaVersion\": " + UpdateStagingService.CurrentStagingSchemaVersion, metadata, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("archiveSha256", metadata, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("stagedAt", metadata, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Stage_RejectsPackageNotNewerThanCurrent()
    {
        using var temp = new TempDir();
        var (_, archivePath) = CreateArchive(temp.Path, "1.19.0");

        var result = NewStagingService().Stage(archivePath, "1.19.0", Path.Combine(temp.Path, "updates"));

        Assert.False(result.Ok);
        Assert.Contains("不高于当前", result.Message);
        Assert.False(Directory.Exists(Path.Combine(temp.Path, "updates", "1.19.0")));
    }

    [Fact]
    public void Stage_RequiresMatchingSignatureWhenPublicKeyProvided()
    {
        using var temp = new TempDir();
        var manifests = NewManifestService();
        var signing = NewSigningService();
        var packageRoot = Path.Combine(temp.Path, "dist");
        Directory.CreateDirectory(Path.Combine(packageRoot, "docs"));
        File.WriteAllText(Path.Combine(packageRoot, "MacLikeCore.exe"), "binary");
        File.WriteAllText(Path.Combine(packageRoot, "docs", "architecture.md"), "# architecture");
        var signer = signing.GenerateKeyPair(Path.Combine(temp.Path, "signer"), "signer");
        var other = signing.GenerateKeyPair(Path.Combine(temp.Path, "other"), "other");
        var signed = signing.Sign(manifests.Create(packageRoot, "1.30.0"), signer.PrivateKeyPath, signer.KeyId);
        manifests.Write(packageRoot, signed);
        var archivePath = Path.Combine(temp.Path, "signed.zip");
        ZipFile.CreateFromDirectory(packageRoot, archivePath, CompressionLevel.Optimal, includeBaseDirectory: true);
        var staging = NewStagingService();

        var wrong = staging.Stage(
            archivePath,
            "1.19.0",
            Path.Combine(temp.Path, "updates-wrong"),
            other.PublicKeyPath);
        var right = staging.Stage(
            archivePath,
            "1.19.0",
            Path.Combine(temp.Path, "updates-right"),
            signer.PublicKeyPath,
            signer.PublicKeyFingerprint);

        Assert.False(wrong.Ok);
        Assert.Contains("签名验证失败", wrong.Message);
        Assert.True(right.Ok, right.Message);
        Assert.True(right.SignatureCheck?.Ok);
        Assert.Equal(signer.PublicKeyFingerprint, right.SignatureCheck?.PublicKeyFingerprint);
    }

    [Fact]
    public void Stage_SamePackageTwice_ReportsAlreadyStaged()
    {
        using var temp = new TempDir();
        var (_, archivePath) = CreateArchive(temp.Path, "1.19.1");
        var staging = NewStagingService();

        var first = staging.Stage(archivePath, "1.19.0", Path.Combine(temp.Path, "updates"));
        var metadataBefore = File.ReadAllText(Path.Combine(first.StagingRoot!, "..", UpdateStagingService.StagingMetadataFileName));
        var second = staging.Stage(archivePath, "1.19.0", Path.Combine(temp.Path, "updates"));
        var metadataAfter = File.ReadAllText(Path.Combine(first.StagingRoot!, "..", UpdateStagingService.StagingMetadataFileName));

        Assert.True(second.Ok, second.Message);
        Assert.True(second.AlreadyStaged);
        Assert.Equal(metadataBefore, metadataAfter);
    }

    [Fact]
    public void Stage_DifferentSameVersion_RequiresOverwrite()
    {
        using var temp = new TempDir();
        var (_, firstArchive) = CreateArchive(temp.Path, "1.19.1", "-a", "first");
        var (_, secondArchive) = CreateArchive(temp.Path, "1.19.1", "-b", "second");
        var staging = NewStagingService();
        var updates = Path.Combine(temp.Path, "updates");

        Assert.True(staging.Stage(firstArchive, "1.19.0", updates).Ok);
        var blocked = staging.Stage(secondArchive, "1.19.0", updates);
        var overwritten = staging.Stage(secondArchive, "1.19.0", updates, overwrite: true);

        Assert.False(blocked.Ok);
        Assert.True(blocked.RequiresOverwriteConfirmation);
        Assert.True(overwritten.Ok, overwritten.Message);
        Assert.Equal("second", File.ReadAllText(Path.Combine(updates, "1.19.1", "app", "MacLikeCore.exe")));
    }

    [Fact]
    public void List_ReturnsStagedVersionsInDescendingOrder()
    {
        using var temp = new TempDir();
        var (_, lower) = CreateArchive(temp.Path, "1.19.1");
        var (_, higher) = CreateArchive(temp.Path, "1.19.2");
        var staging = NewStagingService();
        var updates = Path.Combine(temp.Path, "updates");
        Assert.True(staging.Stage(lower, "1.19.0", updates).Ok);
        Assert.True(staging.Stage(higher, "1.19.0", updates).Ok);

        var list = staging.List(updates, "1.19.0");

        Assert.True(list.Ok, list.Message);
        Assert.Equal(2, list.Updates.Count);
        Assert.Equal("1.19.2", list.Updates[0].Version);
        Assert.True(list.Updates[0].IntegrityOk);
        Assert.True(list.Updates[0].NewerThanCurrent);
    }

    [Fact]
    public void Clean_RequiresConfirmationAndRemovesStagedVersion()
    {
        using var temp = new TempDir();
        var (_, archivePath) = CreateArchive(temp.Path, "1.19.1");
        var staging = NewStagingService();
        var updates = Path.Combine(temp.Path, "updates");
        Assert.True(staging.Stage(archivePath, "1.19.0", updates).Ok);

        var blocked = staging.Clean(updates, "1.19.1", confirmed: false);
        var cleaned = staging.Clean(updates, "1.19.1", confirmed: true);

        Assert.False(blocked.Ok);
        Assert.True(blocked.RequiresConfirmation);
        Assert.True(cleaned.Ok, cleaned.Message);
        Assert.Contains("1.19.1", cleaned.RemovedVersions);
        Assert.True(cleaned.RemovedBytes > 0);
        Assert.False(Directory.Exists(Path.Combine(updates, "1.19.1")));
    }

    [Fact]
    public void CleanOrphans_RemovesOnlyKnownTemporaryDirectories()
    {
        using var temp = new TempDir();
        var (_, archivePath) = CreateArchive(temp.Path, "1.19.1");
        var staging = NewStagingService();
        var updates = Path.Combine(temp.Path, "updates");
        Assert.True(staging.Stage(archivePath, "1.19.0", updates).Ok);

        var extract = Path.Combine(updates, ".extract-" + Guid.NewGuid().ToString("N"));
        var stage = Path.Combine(updates, ".stage-" + Guid.NewGuid().ToString("N"));
        var old = Path.Combine(updates, ".old-" + Guid.NewGuid().ToString("N"));
        var unrelated = Path.Combine(updates, "keep-me");
        var unknownTemporary = Path.Combine(updates, ".extract-not-generated");
        foreach (var directory in new[] { extract, stage, old, unrelated, unknownTemporary })
        {
            Directory.CreateDirectory(directory);
            File.WriteAllText(Path.Combine(directory, "payload.txt"), "x");
        }

        var blocked = staging.CleanOrphans(updates, confirmed: false);
        var pruned = staging.CleanOrphans(updates, confirmed: true);

        Assert.False(blocked.Ok);
        Assert.True(blocked.RequiresConfirmation);
        Assert.True(pruned.Ok, pruned.Message);
        Assert.Equal(3, pruned.RemovedEntries.Count);
        Assert.True(pruned.RemovedBytes > 0);
        Assert.False(Directory.Exists(extract));
        Assert.False(Directory.Exists(stage));
        Assert.False(Directory.Exists(old));
        Assert.True(Directory.Exists(unrelated));
        Assert.True(Directory.Exists(unknownTemporary));
        Assert.True(Directory.Exists(Path.Combine(updates, "1.19.1")));
    }

    [Fact]
    public void Clean_RejectsReparsePointUpdatesRoot()
    {
        using var temp = new TempDir();
        var (_, archivePath) = CreateArchive(temp.Path, "1.19.1");
        var staging = NewStagingService();
        var realUpdates = Path.Combine(temp.Path, "updates-real");
        Assert.True(staging.Stage(archivePath, "1.19.0", realUpdates).Ok);
        var linkedUpdates = Path.Combine(temp.Path, "updates-link");
        CreateJunction(linkedUpdates, realUpdates);

        try
        {
            var clean = staging.Clean(linkedUpdates, "all", all: true, confirmed: true);

            Assert.False(clean.Ok);
            Assert.Contains("重解析点", clean.Message);
            Assert.True(Directory.Exists(Path.Combine(realUpdates, "1.19.1")));
        }
        finally
        {
            RemoveJunction(linkedUpdates);
        }
    }

    [Fact]
    public void Clean_RejectsNestedReparsePoint()
    {
        using var temp = new TempDir();
        var (_, archivePath) = CreateArchive(temp.Path, "1.19.1");
        var staging = NewStagingService();
        var updates = Path.Combine(temp.Path, "updates");
        Assert.True(staging.Stage(archivePath, "1.19.0", updates).Ok);
        var package = Path.Combine(updates, "1.19.1");
        var app = Path.Combine(package, "app");
        var payload = Path.Combine(package, "payload");
        Directory.Move(app, payload);
        CreateJunction(app, payload);

        try
        {
            var clean = staging.Clean(updates, "1.19.1", confirmed: true);

            Assert.False(clean.Ok);
            Assert.Contains(clean.Issues, issue => issue.Contains("重解析点", StringComparison.Ordinal));
            Assert.True(Directory.Exists(app));
            Assert.True(File.Exists(Path.Combine(payload, "MacLikeCore.exe")));
            Assert.True(Directory.Exists(package));
        }
        finally
        {
            RemoveJunction(app);
        }
    }

    [Fact]
    public void Clean_RejectsUnknownVersionAndOutOfBoundsPaths()
    {
        using var temp = new TempDir();
        var (_, archivePath) = CreateArchive(temp.Path, "1.19.1");
        var staging = NewStagingService();
        var updates = Path.Combine(temp.Path, "updates");
        Assert.True(staging.Stage(archivePath, "1.19.0", updates).Ok);
        var notes = Path.Combine(updates, "notes");
        Directory.CreateDirectory(notes);
        File.WriteAllText(Path.Combine(notes, UpdateStagingService.StagingMetadataFileName), "{}");
        var outside = Path.Combine(temp.Path, "outside");
        Directory.CreateDirectory(outside);
        File.WriteAllText(Path.Combine(outside, "keep.txt"), "keep");

        var unknown = staging.Clean(updates, "notes", confirmed: true);
        var escape = staging.Clean(updates, "..\\outside", confirmed: true);
        var all = staging.Clean(updates, "all", all: true, confirmed: true);

        Assert.False(unknown.Ok);
        Assert.Contains("不是可识别", unknown.Message);
        Assert.True(Directory.Exists(notes));
        Assert.False(escape.Ok);
        Assert.True(Directory.Exists(outside));
        Assert.True(File.Exists(Path.Combine(outside, "keep.txt")));
        Assert.True(all.Ok, all.Message);
        Assert.DoesNotContain("notes", all.RemovedVersions);
        Assert.True(Directory.Exists(notes));
        Assert.False(Directory.Exists(Path.Combine(updates, "1.19.1")));
    }

    [Fact]
    public void CleanOrphans_RejectsReparsePointAndPreservesUnknownNames()
    {
        using var temp = new TempDir();
        var (_, archivePath) = CreateArchive(temp.Path, "1.19.1");
        var staging = NewStagingService();
        var updates = Path.Combine(temp.Path, "updates");
        Assert.True(staging.Stage(archivePath, "1.19.0", updates).Ok);
        var outside = Path.Combine(temp.Path, "outside");
        Directory.CreateDirectory(outside);
        File.WriteAllText(Path.Combine(outside, "keep.txt"), "keep");
        var linkedExtract = Path.Combine(updates, ".extract-" + Guid.NewGuid().ToString("N"));
        CreateJunction(linkedExtract, outside);
        var unknownTemporary = Path.Combine(updates, ".extract-not-generated");
        Directory.CreateDirectory(unknownTemporary);
        File.WriteAllText(Path.Combine(unknownTemporary, "payload.txt"), "x");

        try
        {
            var prune = staging.CleanOrphans(updates, confirmed: true);

            Assert.False(prune.Ok);
            Assert.Contains(prune.Issues, issue => issue.Contains("重解析点", StringComparison.Ordinal));
            Assert.True(Directory.Exists(linkedExtract));
            Assert.True(File.Exists(Path.Combine(outside, "keep.txt")));
            Assert.True(Directory.Exists(unknownTemporary));
            Assert.True(Directory.Exists(Path.Combine(updates, "1.19.1")));
        }
        finally
        {
            RemoveJunction(linkedExtract);
        }
    }

    [Fact]
    public void Stats_SummarizesVersionsBytesUpdatableAndResiduals()
    {
        using var temp = new TempDir();
        var (_, lower) = CreateArchive(temp.Path, "1.19.1");
        var (_, higher) = CreateArchive(temp.Path, "1.19.2");
        var staging = NewStagingService();
        var updates = Path.Combine(temp.Path, "updates");
        Assert.True(staging.Stage(lower, "1.19.0", updates).Ok);
        Assert.True(staging.Stage(higher, "1.19.0", updates).Ok);
        var residual = Path.Combine(updates, ".extract-" + Guid.NewGuid().ToString("N"));
        var unrelated = Path.Combine(updates, "keep-me");
        foreach (var directory in new[] { residual, unrelated })
        {
            Directory.CreateDirectory(directory);
            File.WriteAllText(Path.Combine(directory, "payload.txt"), "x");
        }

        var list = staging.List(updates, "1.19.0");
        var stats = staging.Stats(updates, "1.19.0");

        Assert.True(stats.Ok, stats.Message);
        Assert.Equal(2, stats.StagedVersionCount);
        Assert.Equal(new[] { "1.19.2", "1.19.1" }, stats.Versions);
        Assert.True(stats.TotalBytes > 0);
        Assert.Equal(list.Updates.Sum(update => update.TotalSize), stats.PayloadBytes);
        Assert.Equal(2, stats.UpdatableCount);
        Assert.Equal(1, stats.TemporaryResidualCount);
        Assert.True(stats.TemporaryResidualBytes > 0);
        Assert.Empty(stats.Issues);
        Assert.Contains("可更新 2 个", stats.Message);
    }

    [Fact]
    public void Stats_UpdatableRequiresIntegrityMetadataAndNewerVersion()
    {
        using var temp = new TempDir();
        var (_, lower) = CreateArchive(temp.Path, "1.19.1");
        var (_, higher) = CreateArchive(temp.Path, "1.19.2");
        var staging = NewStagingService();
        var updates = Path.Combine(temp.Path, "updates");
        Assert.True(staging.Stage(lower, "1.19.0", updates).Ok);
        Assert.True(staging.Stage(higher, "1.19.0", updates).Ok);
        File.WriteAllText(Path.Combine(updates, "1.19.1", "app", "MacLikeCore.exe"), "tampered");

        var withProblem = staging.Stats(updates, "1.19.0");
        var currentMatchesHigher = staging.Stats(updates, "1.19.2");

        Assert.True(withProblem.Ok, withProblem.Message);
        Assert.Equal(2, withProblem.StagedVersionCount);
        Assert.Equal(1, withProblem.UpdatableCount);
        Assert.True(currentMatchesHigher.Ok, currentMatchesHigher.Message);
        Assert.Equal(0, currentMatchesHigher.UpdatableCount);
    }

    [Fact]
    public void Stats_MissingUpdatesRootReportsZeros()
    {
        using var temp = new TempDir();
        var staging = NewStagingService();

        var stats = staging.Stats(Path.Combine(temp.Path, "updates"), "1.19.0");

        Assert.True(stats.Ok, stats.Message);
        Assert.Equal(0, stats.StagedVersionCount);
        Assert.Equal(0, stats.TotalBytes);
        Assert.Equal(0, stats.PayloadBytes);
        Assert.Equal(0, stats.UpdatableCount);
        Assert.Equal(0, stats.TemporaryResidualCount);
        Assert.Empty(stats.Versions);
    }

    [Fact]
    public void Verify_StagedVersionReportsIntegrityAndSignatureState()
    {
        using var temp = new TempDir();
        var (_, archivePath) = CreateArchive(temp.Path, "1.19.1");
        var staging = NewStagingService();
        var updates = Path.Combine(temp.Path, "updates");
        Assert.True(staging.Stage(archivePath, "1.19.0", updates).Ok);

        var verify = staging.Verify(updates, "1.19.1", currentVersion: "1.19.0");

        Assert.True(verify.Ok, verify.Message);
        Assert.Equal("1.19.1", verify.Target);
        var update = Assert.Single(verify.Updates);
        Assert.True(update.IntegrityOk);
        Assert.Equal(2, update.FileCount);
        Assert.True(update.NewerThanCurrent);
        Assert.Empty(verify.Issues);
    }

    [Fact]
    public void Verify_CorruptStagedFileFailsSingleAndAll()
    {
        using var temp = new TempDir();
        var (_, archivePath) = CreateArchive(temp.Path, "1.19.1");
        var staging = NewStagingService();
        var updates = Path.Combine(temp.Path, "updates");
        Assert.True(staging.Stage(archivePath, "1.19.0", updates).Ok);
        File.WriteAllText(Path.Combine(updates, "1.19.1", "app", "MacLikeCore.exe"), "tampered");

        var single = staging.Verify(updates, "1.19.1", currentVersion: "1.19.0");
        var all = staging.Verify(updates, "all", all: true, currentVersion: "1.19.0");

        Assert.False(single.Ok);
        Assert.Contains("验证失败", single.Message);
        Assert.NotEmpty(single.Issues);
        Assert.False(all.Ok);
        Assert.Contains("1.19.1", all.Issues[0]);
    }

    [Fact]
    public void Verify_MissingVersionFailsAndEmptyAllIsNoOp()
    {
        using var temp = new TempDir();
        var staging = NewStagingService();
        var updates = Path.Combine(temp.Path, "updates");
        Directory.CreateDirectory(updates);

        var missing = staging.Verify(updates, "9.9.9", currentVersion: "1.19.0");
        var emptyAll = staging.Verify(updates, "all", all: true, currentVersion: "1.19.0");

        Assert.False(missing.Ok);
        Assert.Contains("没有暂存目录", missing.Message);
        Assert.True(emptyAll.Ok, emptyAll.Message);
        Assert.Empty(emptyAll.Updates);
        Assert.Empty(emptyAll.Issues);
    }

    [Fact]
    public void List_ToleratesLegacyMetadataWithoutSchemaVersion()
    {
        using var temp = new TempDir();
        var (_, archivePath) = CreateArchive(temp.Path, "1.19.1");
        var staging = NewStagingService();
        var updates = Path.Combine(temp.Path, "updates");
        Assert.True(staging.Stage(archivePath, "1.19.0", updates).Ok);
        var metadataPath = Path.Combine(updates, "1.19.1", UpdateStagingService.StagingMetadataFileName);
        var lines = File.ReadAllLines(metadataPath)
            .Where(line => !line.Contains("\"schemaVersion\"", StringComparison.OrdinalIgnoreCase))
            .ToArray();
        File.WriteAllLines(metadataPath, lines);

        var list = staging.List(updates, "1.19.0");
        var verify = staging.Verify(updates, "1.19.1", currentVersion: "1.19.0");

        Assert.True(list.Ok, list.Message);
        var update = Assert.Single(list.Updates);
        Assert.Equal(UpdateStagingMetadataStatus.Legacy, update.MetadataStatus);
        Assert.True(update.MetadataOk);
        Assert.Equal(0, update.MetadataSchemaVersion);
        Assert.NotNull(update.StagedAt);
        Assert.True(verify.Ok, verify.Message);
    }

    [Fact]
    public void List_ToleratesCorruptMetadataButVerifyFails()
    {
        using var temp = new TempDir();
        var (_, archivePath) = CreateArchive(temp.Path, "1.19.1");
        var staging = NewStagingService();
        var updates = Path.Combine(temp.Path, "updates");
        Assert.True(staging.Stage(archivePath, "1.19.0", updates).Ok);
        File.WriteAllText(
            Path.Combine(updates, "1.19.1", UpdateStagingService.StagingMetadataFileName),
            "{ not-json");

        var list = staging.List(updates, "1.19.0");
        var verify = staging.Verify(updates, "1.19.1", currentVersion: "1.19.0");

        Assert.True(list.Ok, list.Message);
        var update = Assert.Single(list.Updates);
        Assert.True(update.IntegrityOk);
        Assert.False(update.MetadataOk);
        Assert.Equal(UpdateStagingMetadataStatus.Corrupt, update.MetadataStatus);
        Assert.Contains("staging.json", update.MetadataMessage);
        Assert.Contains(update.Issues, issue => issue.Contains("staging.json", StringComparison.OrdinalIgnoreCase));
        Assert.False(verify.Ok);
        Assert.Contains(verify.Issues, issue => issue.Contains("staging.json", StringComparison.OrdinalIgnoreCase));
        Assert.Contains("验证失败", verify.Message);
        Assert.Contains("1.19.1", verify.Issues[0]);
    }

    [Fact]
    public void List_ToleratesUnsupportedSchemaButVerifyFails()
    {
        using var temp = new TempDir();
        var (_, archivePath) = CreateArchive(temp.Path, "1.19.1");
        var staging = NewStagingService();
        var updates = Path.Combine(temp.Path, "updates");
        Assert.True(staging.Stage(archivePath, "1.19.0", updates).Ok);
        var metadataPath = Path.Combine(updates, "1.19.1", UpdateStagingService.StagingMetadataFileName);
        var lines = File.ReadAllLines(metadataPath);
        for (var i = 0; i < lines.Length; i++)
        {
            if (lines[i].Contains("\"schemaVersion\"", StringComparison.OrdinalIgnoreCase))
            {
                lines[i] = "  \"schemaVersion\": 99,";
            }
        }

        File.WriteAllLines(metadataPath, lines);

        var list = staging.List(updates, "1.19.0");
        var verify = staging.Verify(updates, "1.19.1", currentVersion: "1.19.0");

        Assert.True(list.Ok, list.Message);
        var update = Assert.Single(list.Updates);
        Assert.False(update.MetadataOk);
        Assert.Equal(UpdateStagingMetadataStatus.Unsupported, update.MetadataStatus);
        Assert.Equal(99, update.MetadataSchemaVersion);
        Assert.False(verify.Ok);
        Assert.Contains(verify.Issues, issue => issue.Contains("schema v99", StringComparison.OrdinalIgnoreCase));
        Assert.Contains("验证失败", verify.Message);
    }

    [Fact]
    public void List_ToleratesMissingMetadataButVerifyFails()
    {
        using var temp = new TempDir();
        var (_, archivePath) = CreateArchive(temp.Path, "1.19.1");
        var staging = NewStagingService();
        var updates = Path.Combine(temp.Path, "updates");
        Assert.True(staging.Stage(archivePath, "1.19.0", updates).Ok);
        File.Delete(Path.Combine(updates, "1.19.1", UpdateStagingService.StagingMetadataFileName));

        var list = staging.List(updates, "1.19.0");
        var verify = staging.Verify(updates, "1.19.1", currentVersion: "1.19.0");

        Assert.True(list.Ok, list.Message);
        var update = Assert.Single(list.Updates);
        Assert.True(update.IntegrityOk);
        Assert.False(update.MetadataOk);
        Assert.Equal(UpdateStagingMetadataStatus.Missing, update.MetadataStatus);
        Assert.Contains("staging.json", update.MetadataMessage);
        Assert.False(verify.Ok);
        Assert.Contains(verify.Issues, issue => issue.Contains("staging.json", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task MutatingOperationsWaitForStagingLockAndTimeout()
    {
        using var temp = new TempDir();
        var (_, archivePath) = CreateArchive(temp.Path, "1.19.2");
        var staging = NewStagingService();
        var updates = Path.Combine(temp.Path, "updates");
        Assert.True(staging.Stage(archivePath, "1.19.0", updates).Ok);

        var lockName = UpdateStagingService.GetOperationLockName(updates);
        using var holderStarted = new ManualResetEventSlim(false);
        using var releaseHolder = new ManualResetEventSlim(false);
        Exception? holderError = null;
        var holder = new Thread(() =>
        {
            try
            {
                using var held = new Mutex(false, lockName);
                held.WaitOne();
                holderStarted.Set();
                releaseHolder.Wait();
                held.ReleaseMutex();
            }
            catch (Exception ex)
            {
                holderError = ex;
                holderStarted.Set();
            }
        })
        {
            IsBackground = true,
        };
        holder.Start();
        Assert.True(holderStarted.Wait(TimeSpan.FromSeconds(5)));

        try
        {
            var waiting = NewStagingService(TimeSpan.FromMilliseconds(250));
            var task = Task.Run(() => waiting.Clean(updates, "1.19.2", confirmed: true));
            var result = await task.WaitAsync(TimeSpan.FromSeconds(5));

            Assert.False(result.Ok);
            Assert.Contains("等待", result.Message);
            Assert.True(Directory.Exists(Path.Combine(updates, "1.19.2")));
        }
        finally
        {
            releaseHolder.Set();
            holder.Join(TimeSpan.FromSeconds(5));
        }

        Assert.Null(holderError);
    }

    [Fact]
    public async Task ConcurrentStageSerializesMutatingOperations()
    {
        using var temp = new TempDir();
        var (_, firstArchive) = CreateArchive(temp.Path, "1.19.4", "-a", "first");
        var (_, secondArchive) = CreateArchive(temp.Path, "1.19.4", "-b", "second");
        var staging = NewStagingService();
        var updates = Path.Combine(temp.Path, "updates");
        using var gate = new ManualResetEventSlim(false);
        var results = new UpdateStagingResult[2];
        var tasks = new[]
        {
            Task.Run(() =>
            {
                gate.Wait();
                results[0] = staging.Stage(firstArchive, "1.19.0", updates);
            }),
            Task.Run(() =>
            {
                gate.Wait();
                results[1] = staging.Stage(secondArchive, "1.19.0", updates);
            }),
        };

        gate.Set();
        await Task.WhenAll(tasks).WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal(1, results.Count(result => result.Ok));
        var blocked = results.Single(result => !result.Ok);
        Assert.True(blocked.RequiresOverwriteConfirmation, blocked.Message);
        Assert.True(Directory.Exists(Path.Combine(updates, "1.19.4")));
    }

    private static void CreateJunction(string linkPath, string targetPath)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(linkPath)!);
        var startInfo = new ProcessStartInfo
        {
            FileName = "cmd.exe",
            Arguments = $"/d /c mklink /J \"{linkPath}\" \"{targetPath}\"",
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        using var process = Process.Start(startInfo)
            ?? throw new InvalidOperationException("无法启动 cmd.exe 创建目录联接。");
        var output = process.StandardOutput.ReadToEnd();
        var error = process.StandardError.ReadToEnd();
        process.WaitForExit();
        if (process.ExitCode != 0)
        {
            throw new InvalidOperationException(
                $"创建目录联接失败：{linkPath} → {targetPath}；{output}{error}".Trim());
        }
    }

    private static void RemoveJunction(string path)
    {
        try
        {
            if (Directory.Exists(path))
            {
                Directory.Delete(path);
            }
        }
        catch
        {
            // 测试清理失败不改变断言结果。
        }
    }

    private static (string PackageRoot, string ArchivePath) CreateArchive(string tempRoot, string version)
        => CreateArchive(tempRoot, version, string.Empty, "binary");

    private static (string PackageRoot, string ArchivePath) CreateArchive(
        string tempRoot,
        string version,
        string suffix,
        string binary)
    {
        var packageRoot = Path.Combine(tempRoot, "MacLike-Core-v" + version + suffix);
        Directory.CreateDirectory(Path.Combine(packageRoot, "docs"));
        File.WriteAllText(Path.Combine(packageRoot, "MacLikeCore.exe"), binary);
        File.WriteAllText(Path.Combine(packageRoot, "docs", "architecture.md"), "# architecture");
        var manifests = NewManifestService();
        manifests.Write(packageRoot, manifests.Create(packageRoot, version));
        var archivePath = Path.Combine(tempRoot, "MacLike-Core-v" + version + suffix + ".zip");
        ZipFile.CreateFromDirectory(packageRoot, archivePath, CompressionLevel.Optimal, includeBaseDirectory: true);
        return (packageRoot, archivePath);
    }

    private static UpdateStagingService NewStagingService(TimeSpan? lockTimeout = null)
        => new(NewManifestService(), NewSigningService(), new RealDiskFileSystem(), new FakeLog(), lockTimeout);

    private static ReleaseManifestService NewManifestService()
        => new(new RealDiskFileSystem(), new FakeLog());

    private static ReleaseSigningService NewSigningService()
        => new(new RealDiskFileSystem(), new FakeLog());

    private sealed class TempDir : IDisposable
    {
        public TempDir()
        {
            Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "MacLike-stage-" + Guid.NewGuid().ToString("N"));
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
