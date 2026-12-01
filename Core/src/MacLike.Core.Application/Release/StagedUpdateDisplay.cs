using System;
using System.Collections.Generic;
using System.Globalization;

namespace MacLike.Core.Application.Release;

/// <summary>
/// 暂存更新在设置页中的只读展示行。把原始状态拆成独立列，避免 UI 拼成一段长文本。
/// 不包含任何 WPF 类型，便于在 Application 层单测。
/// </summary>
public sealed class StagedUpdateDisplay
{
    public required string Version { get; init; }

    public required string IntegrityText { get; init; }

    public required string SignatureText { get; init; }

    public required string SizeText { get; init; }

    public required string UpdateStateText { get; init; }

    public required string MetadataText { get; init; }

    public required string DetailsText { get; init; }

    public bool IntegrityOk { get; init; }

    public bool SignatureVerified { get; init; }

    public bool MetadataOk { get; init; }

    public bool UpdateAvailable { get; init; }

    public static StagedUpdateDisplay From(StagedUpdateInfo update)
    {
        ArgumentNullException.ThrowIfNull(update);

        var details = new List<string>
        {
            $"{update.Version} · {FormatSize(update.TotalSize)} · {update.FileCount} 个文件",
        };

        if (update.StagedAt is { } stagedAt)
        {
            details.Add("暂存时间：" + stagedAt.ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture));
        }

        if (!update.IntegrityOk && !string.IsNullOrWhiteSpace(update.IntegrityMessage))
        {
            details.Add("完整性：" + update.IntegrityMessage);
        }

        if (!update.MetadataOk && !string.IsNullOrWhiteSpace(update.MetadataMessage))
        {
            details.Add("元数据：" + update.MetadataMessage);
        }

        foreach (var issue in update.Issues)
        {
            if (!string.IsNullOrWhiteSpace(issue) && !details.Contains(issue, StringComparer.Ordinal))
            {
                details.Add(issue);
            }
        }

        return new StagedUpdateDisplay
        {
            Version = update.Version,
            IntegrityText = update.IntegrityOk ? "完整" : "异常",
            SignatureText = update.SignatureKeyId is null
                ? "未签名"
                : update.SignatureVerified ? "已验签" : "带签名未验签",
            SizeText = FormatSize(update.TotalSize),
            UpdateStateText = update.NewerThanCurrent ? "可更新" : "不高于当前",
            MetadataText = MetadataTextFor(update.MetadataStatus),
            DetailsText = string.Join(Environment.NewLine, details),
            IntegrityOk = update.IntegrityOk,
            SignatureVerified = update.SignatureVerified,
            MetadataOk = update.MetadataOk,
            UpdateAvailable = update.NewerThanCurrent,
        };
    }

    private static string MetadataTextFor(UpdateStagingMetadataStatus status)
        => status switch
        {
            UpdateStagingMetadataStatus.Valid => "正常",
            UpdateStagingMetadataStatus.Legacy => "兼容旧版",
            UpdateStagingMetadataStatus.Missing => "缺失",
            UpdateStagingMetadataStatus.Unsupported => "版本不支持",
            UpdateStagingMetadataStatus.Corrupt => "损坏",
            _ => "未知",
        };

    private static string FormatSize(long totalSize)
    {
        var bytes = Math.Max(0, totalSize);
        if (bytes < 1024)
        {
            return $"{bytes} B";
        }

        if (bytes < 1024L * 1024)
        {
            return FormatUnit(bytes / 1024d, "KB");
        }

        if (bytes < 1024L * 1024 * 1024)
        {
            return FormatUnit(bytes / (1024d * 1024), "MB");
        }

        return FormatUnit(bytes / (1024d * 1024 * 1024), "GB");
    }

    private static string FormatUnit(double value, string unit)
        => string.Format(CultureInfo.InvariantCulture, "{0:0.##} {1}", value, unit);
}
