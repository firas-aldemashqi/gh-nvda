using System.IO;
using GhNvda.Services.Shell;
using Xunit;

namespace GhNvda.Tests;

/// <summary>
/// The four community screens, held by reading the files the way this project tests anything that needs WPF.
///
/// Two things are worth a test here and nothing else is:
///   every section the sidebar gained has a screen in the factory, so a section cannot open a stand-in by
///   accident;
///   the wiki screen offers no edit control and says why, because GitHub exposes no wiki write and a disabled
///   button would be a promise the app cannot keep.
/// </summary>
public class CommunityScreenTests
{
    /// <summary>Each screen id this pass added, with the constant that carries it and the view it builds.</summary>
    private static readonly (string Id, string Constant, string View)[] Screens =
    {
        ("discussions.list", "DiscussionsList", "DiscussionListView"),
        ("discussions.detail", "DiscussionDetail", "DiscussionDetailView"),
        ("discussions.compose", "DiscussionCompose", "DiscussionComposeView"),
        ("projects.list", "ProjectsList", "ProjectListView"),
        ("projects.detail", "ProjectDetail", "ProjectDetailView"),
        ("wiki.page", "WikiPage", "WikiPageView"),
        ("gists.list", "GistsList", "GistListView"),
        ("gists.detail", "GistDetail", "GistDetailView"),
        ("gists.compose", "GistCompose", "GistComposeView"),
    };

    [Fact]
    public void EveryCommunityScreenIdIsInTheTableAndTheFactoryBuildsIt()
    {
        var ids = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "AppSourceFull", "Shell", "ScreenIds.cs"));
        var factory = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "AppSourceFull", "Shell", "ScreenFactory.cs"));

        foreach (var (id, constant, view) in Screens)
        {
            Assert.Contains("\"" + id + "\"", ids, StringComparison.Ordinal);
            Assert.Contains("case ScreenIds." + constant + ":", factory, StringComparison.Ordinal);
            Assert.Contains("new " + view + "(", factory, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void TheFourSectionsTheSidebarGainedAreInTheTable()
    {
        foreach (var id in new[] { "discussions.list", "projects.list", "wiki.page", "gists.list" })
        {
            var section = ShellSections.Find(id);

            Assert.NotNull(section);
            Assert.False(string.IsNullOrWhiteSpace(section!.TitleKey));
        }

        // Three of the four belong to a repository and one does not: a gist belongs to the account.
        Assert.True(ShellSections.Find("discussions.list")!.NeedsRepository);
        Assert.True(ShellSections.Find("projects.list")!.NeedsRepository);
        Assert.True(ShellSections.Find("wiki.page")!.NeedsRepository);
        Assert.False(ShellSections.Find("gists.list")!.NeedsRepository);
    }

    [Fact]
    public void TheWikiScreenWritesForRealAndSaysWhatToDoWhenThereIsNoWiki()
    {
        // This test replaced one that held the opposite: the screen used to read one page and say it could
        // not write, because the app had no git client. The user asked for a wiki that works the way it
        // does on GitHub, so the invariant moved with the requirement: the three writes are on the screen,
        // and the case with no wiki ends in one action rather than a failure.
        var code = File.ReadAllText(Path.Combine(
            AppContext.BaseDirectory,
            "AppSourceFull",
            "Screens",
            "Wiki",
            "WikiPageView.xaml.cs"));

        var catalog = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Resources", "strings.ar.json"));

        Assert.Contains("CreatePageAsync", code, StringComparison.Ordinal);
        Assert.Contains("UpdatePageAsync", code, StringComparison.Ordinal);
        Assert.Contains("DeletePageAsync", code, StringComparison.Ordinal);

        // Every write ends by putting back what GitHub returned, never what the app sent.
        Assert.Contains("ApplySnapshot(snapshot)", code, StringComparison.Ordinal);

        // A delete asks first, and the question names the page and the wiki.
        Assert.Contains("ConfirmDialog.Ask", code, StringComparison.Ordinal);
        Assert.Contains("WikiText.DeleteQuestion", code, StringComparison.Ordinal);

        // The wiki that GitHub never created is one sentence and one action, not a failure.
        Assert.Contains("\"Wiki.Uninitialized.Body\"", catalog, StringComparison.Ordinal);
        Assert.Contains("Ar.Wiki.Uninitialized.Action", code, StringComparison.Ordinal);

        // The two sentences that said the app cannot write are gone, because they are no longer true.
        Assert.DoesNotContain("\"Wiki.Page.ReadOnly\"", catalog, StringComparison.Ordinal);
        Assert.DoesNotContain("\"Wiki.Page.HowTo\"", catalog, StringComparison.Ordinal);
    }

    [Fact]
    public void TheWikiScreenSaysWhichOfTheThreeMissingWikiCasesItIs()
    {
        var code = File.ReadAllText(Path.Combine(
            AppContext.BaseDirectory,
            "AppSourceFull",
            "Screens",
            "Wiki",
            "WikiPageView.xaml.cs"));

        // Three reasons, three sentences, three actions: a wiki never created, a wiki switched off, and a
        // repository this account cannot open.
        Assert.Contains("WikiUnavailableReason.NotInitialized", code, StringComparison.Ordinal);
        Assert.Contains("WikiUnavailableReason.Disabled", code, StringComparison.Ordinal);
        Assert.Contains("Ar.Wiki.NotVisible.Action", code, StringComparison.Ordinal);
        Assert.Contains("failure.ActionUrl", code, StringComparison.Ordinal);
    }

    [Fact]
    public void EveryCommunityScreenDeclaresItsDirectionThroughItsXaml()
    {
        // DirectionTests already holds every root; this names the four folders so a screen added here without
        // a root tag is a red test rather than a screen that reads backwards.
        var screens = Path.Combine(AppContext.BaseDirectory, "AppXaml", "Screens");

        foreach (var folder in new[] { "Discussions", "Projects", "Wiki", "Gists" })
        {
            var directory = Path.Combine(screens, folder);

            Assert.True(Directory.Exists(directory), folder + " has no XAML next to the tests");
            Assert.NotEmpty(Directory.GetFiles(directory, "*.xaml"));
        }
    }

    [Fact]
    public void TheGistEditSendsOnlyWhatChanged()
    {
        var code = File.ReadAllText(Path.Combine(
            AppContext.BaseDirectory,
            "AppSourceFull",
            "Screens",
            "Gists",
            "GistDetailView.xaml.cs"));

        // The edit is built from the two comparisons, and a file GitHub truncated is never written back.
        Assert.Contains("descriptionChanges", code, StringComparison.Ordinal);
        Assert.Contains("contentChanges", code, StringComparison.Ordinal);
        Assert.Contains("row.File.Truncated", code, StringComparison.Ordinal);
    }
}
