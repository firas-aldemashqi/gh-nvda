using GhNvda.App.Shell;
using GhNvda.Services.Search;

namespace GhNvda.App.Screens.Search;

/// <summary>
/// The parameter of a search entry: the words the user typed and the kind of search to run. The shell
/// builds it from the one search field, and the screen itself rebuilds it when the user changes the kind
/// and runs the search again.
/// </summary>
public sealed record SearchParameter(string Text, SearchKind Kind)
{
    /// <summary>The words with the spaces the user left at either end removed.</summary>
    public string TrimmedText => (Text ?? string.Empty).Trim();
}

/// <summary>The screen ids the search screens are built under.</summary>
public static class SearchScreenIds
{
    /// <summary>The results of one search, hosted in the list region.</summary>
    public const string Results = ScreenIds.SearchResults;
}
