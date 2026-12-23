namespace GhNvda.Services.Wiki;

/// <summary>
/// One wiki page of one repository, as the screen shows it: the page's own name, its Markdown, the address
/// it lives at on GitHub, and whether it is too large to show whole.
///
/// <see cref="TooLarge"/> exists for the same reason the code screen refuses a file it cannot show in full:
/// a page that stops early and says nothing is the worst outcome for a reader who cannot see that it stops.
/// </summary>
public sealed record WikiPage(
    string RepositoryFullName,
    string PageName,
    string Markdown,
    string WebUrl,
    int CharacterCount,
    bool TooLarge);

/// <summary>
/// One row of the page list: the name the wiki shows, and the file that holds it.
///
/// Both are kept because they are not the same string: GitHub stores a page called "Getting started" as
/// <c>Getting-started.md</c>, and a subpage keeps its folder. The name is what a reader hears; the file is
/// what a write has to open, and guessing one from the other is how a page gets written to the wrong place.
/// </summary>
public sealed record WikiPageEntry(string PageName, string FilePath, bool IsHome)
{
    /// <summary>The name alone, so a list row reads as the page and not as a record dump.</summary>
    public override string ToString() => PageName;
}

/// <summary>
/// One reading of a repository's wiki: every page it holds, and the page that was asked for, read from the
/// same commit so the list and the page cannot disagree.
///
/// <see cref="Page"/> is null when no page was asked for, or when the name asked for is not in the list.
/// </summary>
public sealed record WikiSnapshot(
    string RepositoryFullName,
    IReadOnlyList<WikiPageEntry> Pages,
    WikiPage? Page)
{
    /// <summary>True when the wiki exists and holds no page yet.</summary>
    public bool IsEmpty => Pages.Count == 0;
}

/// <summary>A page to create: the name the reader typed, and its Markdown.</summary>
public sealed record WikiPageDraft(string PageName, string Markdown)
{
    /// <summary>True when the draft names no page, so nothing can be written.</summary>
    public bool IsMissingName => string.IsNullOrWhiteSpace(PageName);
}

/// <summary>A page to change: which page, and the whole Markdown that replaces what it holds now.</summary>
public sealed record WikiPageEdit(string PageName, string Markdown)
{
    /// <summary>True when the edit names no page, so nothing can be written.</summary>
    public bool IsMissingName => string.IsNullOrWhiteSpace(PageName);
}

/// <summary>
/// Who the commit is written as. The wiki is a git repository, so every change carries an author, and
/// GitHub shows it in the page's history. The login is the signed-in account; the address is the account's
/// own noreply address, which is the one GitHub attributes the commit to.
/// </summary>
public sealed record WikiAuthor(string Login)
{
    /// <summary>The name the commit carries.</summary>
    public string Name => string.IsNullOrWhiteSpace(Login) ? "GhNvda" : Login;

    /// <summary>The address the commit carries.</summary>
    public string Email => string.IsNullOrWhiteSpace(Login)
        ? "ghnvda@users.noreply.github.com"
        : Login + "@users.noreply.github.com";
}

/// <summary>
/// Why a wiki cannot be read or written at all. Each reason has one Arabic sentence and one action on the
/// screen, because the three are fixed by different things and none of them is a failure the reader can
/// retry away.
/// </summary>
public enum WikiUnavailableReason
{
    /// <summary>
    /// The repository has never had a wiki page, so GitHub has not created the <c>.wiki.git</c> repository
    /// yet. It appears the moment the first page is saved on the website, and never before.
    /// </summary>
    NotInitialized,

    /// <summary>The repository's wiki feature is switched off in its settings.</summary>
    Disabled,

    /// <summary>The token cannot see the repository, or cannot reach its wiki.</summary>
    NotVisible,
}

/// <summary>
/// The wiki is not there in a way that will not change by trying again: it was never created, it is
/// switched off, or this account cannot reach it. The screen turns the reason into one sentence and one
/// action instead of a failure a reader cannot act on.
/// </summary>
public sealed class WikiUnavailableException : Exception
{
    /// <summary>Creates the failure for one repository and one reason.</summary>
    public WikiUnavailableException(WikiUnavailableReason reason, string owner, string name)
        : base($"The wiki of {owner}/{name} is not available: {reason}.")
    {
        Reason = reason;
        Owner = owner;
        Name = name;
    }

    /// <summary>Which of the three cases this is.</summary>
    public WikiUnavailableReason Reason { get; }

    /// <summary>The repository's owner, for the address the action opens.</summary>
    public string Owner { get; }

    /// <summary>The repository's name, for the address the action opens.</summary>
    public string Name { get; }

    /// <summary>The address the screen's one action opens for this reason.</summary>
    public string ActionUrl => Reason switch
    {
        // The wiki's own address is where GitHub shows the button that creates the first page.
        WikiUnavailableReason.NotInitialized => "https://github.com/" + Owner + "/" + Name + "/wiki",

        // The wiki switch lives on the repository's settings page.
        WikiUnavailableReason.Disabled => "https://github.com/" + Owner + "/" + Name + "/settings",

        // Nothing to change here: the repository itself is what the account cannot open.
        _ => "https://github.com/" + Owner + "/" + Name,
    };
}

/// <summary>
/// Somebody else changed the wiki between this clone and this push, so the push was refused rather than
/// overwriting their page. <see cref="Snapshot"/> is the wiki as GitHub holds it now, read after the
/// refusal, so the screen can show the current pages instead of the ones the app was about to write.
/// </summary>
public sealed class WikiConflictException : Exception
{
    /// <summary>Creates the failure with the wiki as it is now, when it could be read back.</summary>
    public WikiConflictException(string message, WikiSnapshot? snapshot, Exception? inner = null)
        : base(message, inner)
    {
        Snapshot = snapshot;
    }

    /// <summary>The wiki as GitHub holds it now, or null when reading it back also failed.</summary>
    public WikiSnapshot? Snapshot { get; }
}

/// <summary>
/// A page with this name is already in the wiki, so creating it would overwrite what someone wrote there.
/// The screen offers the existing page instead.
/// </summary>
public sealed class WikiPageExistsException : Exception
{
    /// <summary>Creates the failure for the page that already exists.</summary>
    public WikiPageExistsException(string pageName, WikiSnapshot? snapshot)
        : base($"The wiki already has a page named {pageName}.")
    {
        PageName = pageName;
        Snapshot = snapshot;
    }

    /// <summary>The name that is already taken.</summary>
    public string PageName { get; }

    /// <summary>The wiki as it is, so the screen can select the existing page.</summary>
    public WikiSnapshot? Snapshot { get; }
}
