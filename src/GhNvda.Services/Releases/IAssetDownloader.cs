namespace GhNvda.Services.Releases;

/// <summary>
/// One file to bring down: which repository it belongs to, which release, and the file itself.
/// The repository and the release decide the folder, so two projects that ship a file with the same name
/// never land on top of each other.
/// </summary>
public sealed record AssetDownloadRequest(string Owner, string Repository, string TagName, ReleaseAsset Asset);

/// <summary>Where a finished download went and how many bytes were written.</summary>
public sealed record AssetDownloadResult(string FilePath, long BytesWritten);

/// <summary>
/// Brings one release file to the user's machine and says where it landed. It reports bytes as they
/// arrive, so a screen can carry a progress bar a reader can follow, and it refuses to call a download
/// finished unless the file it wrote is the size GitHub said it would be.
/// </summary>
public interface IAssetDownloader
{
    /// <summary>
    /// Downloads one file and returns its path. <paramref name="progress"/> receives the number of bytes
    /// written so far. A failure is a <see cref="GhNvda.Contracts.Models.GitHubException"/> with the kind
    /// the API layer uses, so the screen shows the same Arabic sentence it shows anywhere else; a
    /// cancellation by the caller is an <see cref="OperationCanceledException"/>.
    /// </summary>
    Task<AssetDownloadResult> DownloadAsync(
        AssetDownloadRequest request,
        IProgress<long>? progress,
        CancellationToken ct);
}
