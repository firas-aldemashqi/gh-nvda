using GhNvda.Contracts.Localization;

namespace GhNvda.Services.Releases;

/// <summary>
/// The operation ids the release screens log under. The value is what the log file stores, so it never
/// changes once shipped; the Arabic name is in the catalog under the matching Log.Operation key.
/// The ids themselves are the contracts' constants, so a log entry written by a screen and one written
/// by the shell cannot name the same operation two different ways.
/// </summary>
public static class ReleaseOperations
{
    /// <summary>Loading the release list or the tag list of one repository.</summary>
    public const string List = LogOperations.ReleaseList;

    /// <summary>Loading one release with its files.</summary>
    public const string Detail = LogOperations.ReleaseDetail;

    /// <summary>Downloading one file of a release.</summary>
    public const string Download = LogOperations.ReleaseDownload;

    /// <summary>Creating one release. Added by the releases and repositories write pass.</summary>
    public const string Create = LogOperations.ReleaseCreate;

    /// <summary>Editing one release. Added by the releases and repositories write pass.</summary>
    public const string Update = LogOperations.ReleaseUpdate;

    /// <summary>Deleting one release. Added by the releases and repositories write pass.</summary>
    public const string Delete = LogOperations.ReleaseDelete;

    /// <summary>Uploading one file to a release. Added by the releases and repositories write pass.</summary>
    public const string UploadAsset = LogOperations.ReleaseAssetUpload;
}
