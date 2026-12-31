namespace GhNvda.Services.Updates;

/// <summary>The installed distribution edition of the app, so updates match Light to Light and Full to Full.</summary>
public enum AppEdition
{
    /// <summary>Framework-dependent build requiring .NET 10 Desktop Runtime.</summary>
    Light,

    /// <summary>Self-contained build carrying its own .NET 10 Desktop Runtime.</summary>
    Full,
}

/// <summary>The outcome of checking GitHub Releases for a newer version.</summary>
public sealed record UpdateCheckResult(
    bool Succeeded,
    bool IsUpdateAvailable,
    AppEdition Edition,
    Version CurrentVersion,
    Version? LatestVersion,
    string LatestTag,
    string ReleaseTitle,
    string ReleaseNotes,
    DateTimeOffset? PublishedAt,
    string ReleasePageUrl,
    string AssetFileName,
    string AssetDownloadUrl,
    long AssetSizeBytes,
    string? ChecksumFileUrl,
    string StatusKey,
    IReadOnlyList<string> StatusArguments);

/// <summary>Progress reported while downloading an update installer.</summary>
public sealed record UpdateDownloadProgress(long BytesDownloaded, long TotalBytes)
{
    /// <summary>Download percentage clamped to 0..100.</summary>
    public int Percent => TotalBytes > 0
        ? (int)Math.Clamp(BytesDownloaded * 100L / TotalBytes, 0, 100)
        : 0;
}

/// <summary>Outcome of downloading and verifying an update installer.</summary>
public sealed record UpdateDownloadResult(bool Succeeded, string? FilePath, string StatusKey);
