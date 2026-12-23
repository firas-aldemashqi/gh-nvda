using GhNvda.Contracts.Formatting;
using GhNvda.Contracts.Localization;

namespace GhNvda.Services.Wiki;

/// <summary>
/// Every Arabic sentence the wiki screen shows, built in one place so it can be tested without a window.
///
/// The two sentences that matter most here are the honest ones: <see cref="EditingNotAvailable"/> says the
/// app cannot edit a wiki page and why, and <see cref="NoPageList"/> says why the screen asks for a page
/// name instead of listing the pages. Neither offers a control that would fail.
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

    /// <summary>
    /// What the screen says about a page too large to show whole: its size, and where to read all of it.
    /// It never shows a part of it as if it were the page.
    /// </summary>
    public static string TooLarge(int characters, string url) =>
        Strings.Format(Ar.Wiki.Page.TooLarge, NumberText.Format(characters), Bidi.Isolate(url));

    /// <summary>
    /// Why the app cannot edit a wiki page. GitHub exposes no API for wikis, and a write is a git push to
    /// the wiki's own repository, which this app does not carry.
    /// </summary>
    public static string EditingNotAvailable => Ar.Wiki.Page.ReadOnly;

    /// <summary>Why the screen asks for a page name instead of listing the wiki's pages.</summary>
    public static string NoPageList => Ar.Wiki.Page.HowTo;
}
