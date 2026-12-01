using System;
using System.Collections.Generic;

namespace MacLike.Core.Application.Release;

public sealed class ReleaseFileInfo
{
    public required string Path { get; init; }

    public required long Size { get; init; }

    public required string Sha256 { get; init; }
}

public sealed class ReleaseSignature
{
    public required string Algorithm { get; init; }

    public required string KeyId { get; init; }

    public required string Value { get; init; }
}

public sealed class ReleaseManifest
{
    public required string Product { get; init; }

    public required string Version { get; init; }

    public required string Channel { get; init; }

    public required DateTimeOffset GeneratedAt { get; init; }

    public required long TotalSize { get; init; }

    public required List<ReleaseFileInfo> Files { get; init; }

    public ReleaseSignature? Signature { get; init; }
}

public sealed class ReleaseVerifyResult
{
    public required bool Ok { get; init; }

    public required string Message { get; init; }

    public required string Root { get; init; }

    public IReadOnlyList<string> Issues { get; init; } = Array.Empty<string>();

    public ReleaseManifest? Manifest { get; init; }
}

public sealed class ReleaseCheckResult
{
    public required string Status { get; init; }

    public required string Message { get; init; }

    public required string CurrentVersion { get; init; }

    public required string ManifestVersion { get; init; }

    public bool UpdateAvailable { get; init; }
}
