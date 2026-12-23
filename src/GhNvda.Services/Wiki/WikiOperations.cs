using GhNvda.Contracts.Localization;

namespace GhNvda.Services.Wiki;

/// <summary>
/// The operation id the wiki screen logs under. The value is what the log file stores, so it never changes
/// once shipped; the Arabic name is in the catalog under the matching Log.Operation key.
/// </summary>
public static class WikiOperations
{
    /// <summary>Reading one page of one repository's wiki.</summary>
    public const string Page = LogOperations.WikiPage;
}
