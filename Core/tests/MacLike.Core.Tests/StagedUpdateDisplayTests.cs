using System;
using System.Collections.Generic;
using MacLike.Core.Application.Release;
using Xunit;

namespace MacLike.Core.Tests;

public sealed class StagedUpdateDisplayTests
{
    [Fact]
    public void From_FormatsHealthyStagedUpdateAsSeparateColumns()
    {
        var update = NewUpdate(
            "1.20.0",
            fileCount: 2,
            totalSize: 1536,
            stagedAt: DateTimeOffset.Parse("2026-11-29T10:00:00+00:00"),
            signatureKeyId: "release-2026",
            signatureVerified: true,
            newerThanCurrent: true,
            metadataMessage: "staging.json schema v1 有效。");

        var row = StagedUpdateDisplay.From(update);

        Assert.Equal("1.20.0", row.Version);
        Assert.Equal("完整", row.IntegrityText);
        Assert.Equal("已验签", row.SignatureText);
        Assert.Equal("1.5 KB", row.SizeText);
        Assert.Equal("可更新", row.UpdateStateText);
        Assert.Equal("正常", row.MetadataText);
        Assert.True(row.IntegrityOk);
        Assert.True(row.SignatureVerified);
        Assert.True(row.MetadataOk);
        Assert.True(row.UpdateAvailable);
        Assert.Contains("2 个文件", row.DetailsText);
        Assert.Contains("暂存时间：", row.DetailsText);
    }

    [Fact]
    public void From_MarksProblemsAndKeepsDetailsForTooltip()
    {
        var update = NewUpdate(
            "1.19.4",
            integrityOk: false,
            integrityMessage: "文件大小不符：MacLikeCore.exe",
            fileCount: 2,
            totalSize: 999,
            metadataStatus: UpdateStagingMetadataStatus.Corrupt,
            metadataSchemaVersion: 0,
            metadataMessage: "staging.json 无法解析：JSON 格式无效。",
            issues: new[]
            {
                "文件 SHA256 不符：MacLikeCore.exe",
                "staging.json 无法解析：JSON 格式无效。",
            });

        var row = StagedUpdateDisplay.From(update);

        Assert.Equal("异常", row.IntegrityText);
        Assert.Equal("未签名", row.SignatureText);
        Assert.Equal("999 B", row.SizeText);
        Assert.Equal("不高于当前", row.UpdateStateText);
        Assert.Equal("损坏", row.MetadataText);
        Assert.False(row.IntegrityOk);
        Assert.False(row.SignatureVerified);
        Assert.False(row.MetadataOk);
        Assert.False(row.UpdateAvailable);
        Assert.Contains("完整性：文件大小不符", row.DetailsText);
        Assert.Contains("文件 SHA256 不符", row.DetailsText);
        Assert.Contains("staging.json 无法解析", row.DetailsText);
    }

    [Theory]
    [InlineData(UpdateStagingMetadataStatus.Missing, "缺失")]
    [InlineData(UpdateStagingMetadataStatus.Legacy, "兼容旧版")]
    [InlineData(UpdateStagingMetadataStatus.Valid, "正常")]
    [InlineData(UpdateStagingMetadataStatus.Unsupported, "版本不支持")]
    [InlineData(UpdateStagingMetadataStatus.Corrupt, "损坏")]
    public void From_MapsMetadataStatusToConciseText(UpdateStagingMetadataStatus status, string expected)
    {
        var row = StagedUpdateDisplay.From(NewUpdate(
            "1.20.0",
            metadataStatus: status,
            metadataSchemaVersion: status == UpdateStagingMetadataStatus.Valid ? 1 : 0,
            metadataOk: status is UpdateStagingMetadataStatus.Valid or UpdateStagingMetadataStatus.Legacy));

        Assert.Equal(expected, row.MetadataText);
    }

    [Theory]
    [InlineData(0, "0 B")]
    [InlineData(1023, "1023 B")]
    [InlineData(1536, "1.5 KB")]
    [InlineData(3407872, "3.25 MB")]
    [InlineData(2147483648, "2 GB")]
    public void From_FormatsByteSizesWithoutLocaleDrift(long totalSize, string expected)
    {
        var row = StagedUpdateDisplay.From(NewUpdate("1.20.0", totalSize: totalSize));

        Assert.Equal(expected, row.SizeText);
    }

    private static StagedUpdateInfo NewUpdate(
        string version,
        bool integrityOk = true,
        string integrityMessage = "逐文件校验通过。",
        int fileCount = 0,
        long totalSize = 0,
        DateTimeOffset? stagedAt = null,
        string? signatureKeyId = null,
        bool signatureVerified = false,
        bool newerThanCurrent = false,
        UpdateStagingMetadataStatus metadataStatus = UpdateStagingMetadataStatus.Valid,
        int metadataSchemaVersion = 1,
        bool? metadataOk = null,
        string metadataMessage = "",
        IReadOnlyList<string>? issues = null)
        => new()
        {
            Version = version,
            PackageRoot = @"C:\temp\updates\" + version,
            AppRoot = @"C:\temp\updates\" + version + @"\app",
            AppExists = true,
            IntegrityOk = integrityOk,
            IntegrityMessage = integrityMessage,
            FileCount = fileCount,
            TotalSize = totalSize,
            StagedAt = stagedAt,
            SignatureKeyId = signatureKeyId,
            SignatureVerified = signatureVerified,
            NewerThanCurrent = newerThanCurrent,
            MetadataStatus = metadataStatus,
            MetadataSchemaVersion = metadataSchemaVersion,
            MetadataOk = metadataOk ?? (metadataStatus is UpdateStagingMetadataStatus.Valid or UpdateStagingMetadataStatus.Legacy),
            MetadataMessage = metadataMessage,
            Issues = issues ?? Array.Empty<string>(),
        };
}
