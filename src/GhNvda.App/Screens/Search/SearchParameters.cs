using GhNvda.App.Shell;
using GhNvda.Services.Search;

namespace GhNvda.App.Screens.Search;

/// <summary>
/// The parameter of a search entry: the words the user typed, the kind of search to run, and the
/// qualifiers that narrow it. The shell builds it from the one search field, with no qualifiers; the
/// screen itself rebuilds it when the user changes the kind or a qualifier and runs the search again, and
/// an organization row opens one that carries an organization and no words.
/// </summary>
public sealed record SearchParameter(string Text, SearchKind Kind, SearchQualifiers? Qualifiers = null)
{
    /// <summary>The words with the spaces the user left at either end removed.</summary>
    public string TrimmedText => (Text ?? string.Empty).Trim();

    /// <summary>The qualifiers, defaulting to none when the caller left them out.</summary>
    public SearchQualifiers Filters => Qualifiers ?? SearchQualifiers.None;
}

/// <summary>The screen ids the search screens are built under.</summary>
public static class SearchScreenIds
{
    /// <summary>The results of one search, hosted in the list region.</summary>
    public const string Results = ScreenIds.SearchResults;
}
