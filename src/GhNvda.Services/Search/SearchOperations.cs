using GhNvda.Contracts.Localization;

namespace GhNvda.Services.Search;

/// <summary>
/// The operation id the search screen logs under. The value is what the log file stores, so it never
/// changes once shipped; the Arabic name is in the catalog under the matching Log.Operation key.
/// The id itself is the contracts' constant, so a log entry written by the screen and one written by
/// the shell cannot name the same operation two different ways.
/// </summary>
public static class SearchOperations
{
    /// <summary>One search, from the words the user typed to the page that came back.</summary>
    public const string Run = LogOperations.Search;
}
