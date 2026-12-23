using GhNvda.Contracts.Localization;

namespace GhNvda.Services.Wiki;

/// <summary>
/// The operation ids the wiki screen logs under. The values are what the log file stores, so they never
/// change once shipped; the Arabic names are in the catalog under the matching Log.Operation keys.
///
/// The four are separate because they are separate failures a reader has to tell apart: a page list that did
/// not load is not a page that was not saved, and a page that was not deleted is not a page that was not
/// created.
/// </summary>
public static class WikiOperations
{
    /// <summary>Reading the page list of one repository's wiki.</summary>
    public const string Pages = LogOperations.WikiPages;

    /// <summary>Reading one page of one repository's wiki.</summary>
    public const string Page = LogOperations.WikiPage;

    /// <summary>Creating one page.</summary>
    public const string PageCreate = LogOperations.WikiPageCreate;

    /// <summary>Saving a new text into one page.</summary>
    public const string PageUpdate = LogOperations.WikiPageUpdate;

    /// <summary>Deleting one page.</summary>
    public const string PageDelete = LogOperations.WikiPageDelete;
}
