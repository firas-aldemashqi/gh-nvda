using GhNvda.Contracts.Localization;

namespace GhNvda.Services.Gists;

/// <summary>
/// The operation ids the gist screens log under. The value is what the log file stores, so it never changes
/// once shipped; the Arabic name is in the catalog under the matching Log.Operation key.
/// </summary>
public static class GistOperations
{
    /// <summary>Loading the account's gists.</summary>
    public const string List = LogOperations.GistList;

    /// <summary>Loading one gist with its files.</summary>
    public const string Detail = LogOperations.GistDetail;

    /// <summary>Creating one gist.</summary>
    public const string Create = LogOperations.GistCreate;

    /// <summary>Changing one gist's description or one of its files.</summary>
    public const string Update = LogOperations.GistUpdate;
}
