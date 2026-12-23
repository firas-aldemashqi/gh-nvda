using GhNvda.Contracts.Formatting;
using GhNvda.Contracts.Localization;

namespace GhNvda.Services.Search;

/// <summary>
/// Every Arabic sentence a search row and a search status line can say, built in one place so it can be
/// tested without a window and so the list, the status pane and the announcements cannot word the same
/// fact differently.
///
/// Two rules hold the rows together: a row names what it is and where it lives (a kind, a repository and
/// the number or path inside it), never a bare title; and every Latin value (a repository name, a path,
/// a number, a date) is isolated with <see cref="Bidi.Isolate"/> so an Arabic sentence around it cannot
/// reorder it.
/// </summary>
public static class SearchText
{
    /// <summary>The one automation name a result row is read as.</summary>
    public static string DescribeHit(SearchHit hit)
    {
        ArgumentNullException.ThrowIfNull(hit);

        return hit.Kind switch
        {
            SearchKind.Issues => Strings.Format(
                Ar.Search.Row.Issue,
                Bidi.Isolate(NumberText.Format(hit.Number ?? 0)),
                Where(hit),
                Bidi.Isolate(hit.Title)),

            SearchKind.PullRequests => Strings.Format(
                Ar.Search.Row.PullRequest,
                Bidi.Isolate(NumberText.Format(hit.Number ?? 0)),
                Where(hit),
                Bidi.Isolate(hit.Title)),

            SearchKind.Code => Strings.Format(
                Ar.Search.Row.Code,
                Bidi.Isolate(hit.Path ?? hit.Title),
                Where(hit)),

            // A repository row is the same sentence the repository list uses, because it is the same
            // fact: the name, the visibility and when it last changed.
            _ => Strings.Format(
                Ar.Repo.List.Item.A11y,
                Bidi.Isolate(hit.HasRepository ? hit.FullName : hit.Title),
                hit.IsPrivate ? Ar.Repo.List.Visibility.Private : Ar.Repo.List.Visibility.Public,
                hit.UpdatedAt is { } updated ? Bidi.Isolate(DateText.Format(updated)) : Ar.Common.Unknown),
        };
    }

    /// <summary>Where a row lives, as the fragment the row templates carry.</summary>
    public static string Where(SearchHit hit)
    {
        ArgumentNullException.ThrowIfNull(hit);

        return hit.HasRepository
            ? Strings.Format(Ar.Search.Where.Repository, Bidi.Isolate(hit.FullName))
            : Ar.Search.Where.Unknown;
    }

    /// <summary>
    /// How many results there are, in one sentence, including how many of them are on screen when the
    /// list is still shorter than the answer. The count is GitHub's own total, never fewer than the rows
    /// that are already visible.
    /// </summary>
    public static string CountLine(int total, int shown)
    {
        var whole = Math.Max(total, shown);

        return shown >= whole
            ? Strings.Format(Ar.Search.Status.FoundAll, NumberText.Format(whole))
            : Strings.Format(Ar.Search.Status.Found, NumberText.Format(whole), NumberText.Format(shown));
    }

    /// <summary>The sentence for a search that found nothing, which is a result and not a failure.</summary>
    public static string NoneLine => Ar.Search.Status.None;

    /// <summary>The sentence that says GitHub timed out and the list may be missing results.</summary>
    public static string IncompleteLine => Ar.Search.Status.Incomplete;

    /// <summary>The Arabic name of one kind of search, as the kind list shows it.</summary>
    public static string KindName(SearchKind kind) => kind switch
    {
        SearchKind.Issues => Ar.Search.Kind.Issues,
        SearchKind.PullRequests => Ar.Search.Kind.PullRequests,
        SearchKind.Code => Ar.Search.Kind.Code,
        _ => Ar.Search.Kind.Repositories,
    };

    /// <summary>
    /// The element id a screen restores focus to for this row. It carries the kind and the one field
    /// that names the row inside its repository, so two rows of different kinds can never collide.
    /// </summary>
    public static string FocusId(SearchHit hit)
    {
        ArgumentNullException.ThrowIfNull(hit);

        var key = hit.Kind switch
        {
            SearchKind.Issues or SearchKind.PullRequests => "issue:" + NumberText.Format(hit.Number ?? 0),
            SearchKind.Code => "file:" + (hit.Path ?? string.Empty),
            _ => "repo:" + hit.FullName,
        };

        return "search:" + KindToken(hit.Kind) + ":" + key;
    }

    /// <summary>A stable, untranslated token per kind, for the element ids the shell remembers.</summary>
    public static string KindToken(SearchKind kind) => kind switch
    {
        SearchKind.Issues => "issues",
        SearchKind.PullRequests => "pullRequests",
        SearchKind.Code => "code",
        _ => "repositories",
    };
}
