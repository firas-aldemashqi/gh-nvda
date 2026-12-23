namespace GhNvda.Services.Releases;

/// <summary>
/// One file to send to a release: which repository and release it belongs to, where the file is on this
/// machine, and an optional label GitHub shows beside it.
///
/// The release is named by its numeric id, not by its tag, because that is what the upload address
/// takes: the tag is a moving label a person reads, and the id is the release itself.
/// </summary>
public sealed record AssetUploadRequest(string Owner, string Repository, long ReleaseId, string FilePath, string? Label = null);

/// <summary>
/// Sends one file from this machine to a release and reports how much of it has gone, so a screen can
/// carry a progress bar a reader can follow. An upload is the one write the app makes that can take
/// minutes, which is why it reports bytes instead of finishing silently.
/// </summary>
public interface IAssetUploader
{
    /// <summary>
    /// Uploads one file and answers with the asset GitHub created, which is what the detail screen adds
    /// to its list. <paramref name="progress"/> receives the number of bytes sent so far. A failure is a
    /// <see cref="GhNvda.Contracts.Models.GitHubException"/> with the kind the API layer uses, so the
    /// screen shows the same Arabic sentence it shows anywhere else; a cancellation by the caller is an
    /// <see cref="OperationCanceledException"/>.
    /// </summary>
    Task<ReleaseAsset> UploadAsync(AssetUploadRequest request, IProgress<long>? progress, CancellationToken ct);
}
