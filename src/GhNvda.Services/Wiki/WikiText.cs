using GhNvda.Contracts.Formatting;
using GhNvda.Contracts.Localization;

namespace GhNvda.Services.Wiki;

/// <summary>
/// Every Arabic sentence the wiki screen shows, built in one place so it can be tested without a window.
///
/// The three sentences that carry the most weight are the ones a reader needs when something is not there:
/// <see cref="Uninitialized"/> says why a repository has no wiki yet and what to do once, <see cref="Conflict"/>
/// says that someone else wrote first and that nothing was overwritten, and <see cref="DeleteQuestion"/> says
/// what a deletion removes and that it cannot be undone.
/// </summary>
public static class WikiText
{
    /// <summary>The line that names the repository a page belongs to.</summary>
    public static string RepositoryLine(string fullName) =>
        Strings.Format(Ar.Wiki.Page.Repository, Bidi.Isolate(fullName));

    /// <summary>The address of the page on GitHub, as one line a reader can copy into a browser.</summary>
    public static string AddressLine(string url) =>
        Strings.Format(Ar.Wiki.Page.Address, Bidi.Isolate(url));

    /// <summary>The sentence spoken after a page was read, with the page's own name.</summary>
    public static string Loaded(string pageName) =>
        Strings.Format(Ar.Wiki.Page.Loaded, Bidi.Isolate(pageName));

    /// <summary>The sentence spoken after the page list was read.</summary>
    public static string ListLoaded(int count) =>
        Strings.Format(Ar.Wiki.List.Loaded, NumberText.Format(count));

    /// <summary>
    /// What the screen says about a page too large to show whole: its size, and where to read all of it.
    /// It never shows a part of it as if it were the page.
    /// </summary>
    public static string TooLarge(int characters, string url) =>
        Strings.Format(Ar.Wiki.Page.TooLarge, NumberText.Format(characters), Bidi.Isolate(url));

    /// <summary>The sentence spoken after a page was created.</summary>
    public static string Created(string pageName) =>
        Strings.Format(Ar.Wiki.Created, Bidi.Isolate(pageName));

    /// <summary>The sentence spoken after a page was saved.</summary>
    public static string Saved(string pageName) =>
        Strings.Format(Ar.Wiki.Saved, Bidi.Isolate(pageName));

    /// <summary>The sentence spoken after a page was deleted.</summary>
    public static string Deleted(string pageName) =>
        Strings.Format(Ar.Wiki.Deleted, Bidi.Isolate(pageName));

    /// <summary>
    /// The question a deletion asks before it happens: which page, in which wiki, and that it cannot be
    /// undone. It is one sentence per fact so a reader can step through it.
    /// </summary>
    public static string DeleteQuestion(string pageName, string repository) =>
        Strings.Format(Ar.Wiki.Confirm.Delete.Question, Bidi.Isolate(pageName), Bidi.Isolate(repository));

    /// <summary>What the screen says when the push was refused because someone else wrote first.</summary>
    public static string Conflict => Ar.Wiki.Conflict;

    /// <summary>What the screen says when the token may read the wiki but not write it.</summary>
    public static string NoPermission => Ar.Wiki.Permission;

    /// <summary>What the screen says when a create names a page that already exists.</summary>
    public static string Exists(string pageName) =>
        Strings.Format(Ar.Wiki.Exists, Bidi.Isolate(pageName));

    /// <summary>The one sentence and one action for a wiki GitHub has never created.</summary>
    public static string Uninitialized => Ar.Wiki.Uninitialized.Body;

    /// <summary>The one sentence and one action for a repository whose wiki is switched off.</summary>
    public static string Disabled => Ar.Wiki.Disabled.Body;

    /// <summary>The one sentence for a repository this account cannot open.</summary>
    public static string NotVisible => Ar.Wiki.NotVisible.Body;

    /// <summary>
    /// What the screen says when the browser did not take the address: the address itself, so the reader
    /// can open it without the app.
    /// </summary>
    public static string BrowserFailed(string url) =>
        Strings.Format(Ar.Wiki.BrowserFailed, Bidi.Isolate(url));
}
