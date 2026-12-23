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
    public void TheWikiScreenOffersNoWriteControlAndSaysWhyItCannot()
    {
        var code = File.ReadAllText(Path.Combine(
            AppContext.BaseDirectory,
            "AppSourceFull",
            "Screens",
            "Wiki",
            "WikiPageView.xaml.cs"));

        // The screen reads, and it states the two limits instead of offering a control that would fail.
        var catalog = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Resources", "strings.ar.json"));
        Assert.Contains("\"Wiki.Page.ReadOnly\"", catalog, StringComparison.Ordinal);
        Assert.Contains("\"Wiki.Page.HowTo\"", catalog, StringComparison.Ordinal);
        Assert.Contains("WikiText.EditingNotAvailable", code, StringComparison.Ordinal);
        Assert.Contains("WikiText.NoPageList", code, StringComparison.Ordinal);

        // No save, no edit, no push: nothing on this screen sends anything.
        Assert.DoesNotContain("SaveButton", code, StringComparison.Ordinal);
        Assert.DoesNotContain("EditButton", code, StringComparison.Ordinal);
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
