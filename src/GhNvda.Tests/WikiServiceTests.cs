using System.Text.Json;
using GhNvda.Contracts.Abstractions;
using GhNvda.Contracts.Models;
using GhNvda.Services.Wiki;
using LibGit2Sharp;
using Xunit;

namespace GhNvda.Tests;

/// <summary>
/// The wiki as a git client, held two ways.
///
/// The pure part is checked directly: the file name a page becomes, the name a file is shown as, the address
/// a page lives at, and which typed names Windows can store at all.
///
/// The rest runs against a real bare repository on this machine, which is the same libgit2 code path GitHub
/// takes: the same clone, the same commit, the same push, the same fetch. Nothing is stubbed except the one
/// REST call that answers "is the wiki switched on", and the tests read the wiki back through the service
/// and through libgit2 to prove the write reached the remote rather than a copy of it.
///
/// What no test here can prove is GitHub's own behaviour over the network: its credentials, its refusals and
/// the moment it creates the .wiki.git repository. Those are stated in the report as unverified.
/// </summary>
public class WikiServiceTests
{
    [Theory]
    [InlineData("Home", "Home.md")]
    [InlineData("Home.md", "Home.md")]
    [InlineData("  Getting started  ", "Getting-started.md")]
    [InlineData("/Guide/", "Guide.md")]
    [InlineData("notes.MD", "notes.MD")]
    [InlineData("Release notes.md", "Release-notes.md")]
    public void APageNameBecomesTheFileTheWikiStores(string typed, string expected)
    {
        Assert.Equal(expected, GitWikiService.FileName(typed));
    }

    [Theory]
    [InlineData("Home.md", "Home")]
    [InlineData("Getting-started.md", "Getting started")]
    [InlineData("Guide/Setup-steps.md", "Guide/Setup steps")]
    [InlineData("notes", "notes")]
    public void AFileIsShownWithItsOwnNameBack(string filePath, string expected)
    {
        Assert.Equal(expected, GitWikiService.DisplayName(filePath));
    }

    [Fact]
    public void TheWebAddressIsGitHubsOwnPageAddressWithoutTheSuffix()
    {
        Assert.Equal(
            "https://github.com/octocat/hello-world/wiki/Getting-started",
            GitWikiService.WebUrl("octocat", "hello-world", "Getting started"));
    }

    [Theory]
    [InlineData("Release notes", true)]
    [InlineData("Home", true)]
    [InlineData("دليل البناء", true)]
    [InlineData("", false)]
    [InlineData("   ", false)]
    [InlineData("Guide/Setup", false)]
    [InlineData("what?", false)]
    [InlineData("a:b", false)]
    [InlineData("...", false)]
    public void OnlyANameWindowsCanStoreIsAccepted(string typed, bool expected)
    {
        Assert.Equal(expected, GitWikiService.IsValidNewName(typed));
    }

    [Fact]
    public void ALibGit2RefusalOfANonFastForwardPushIsAConflictAndNotAFailure()
    {
        // libgit2's own words for the case: the remote holds a commit this clone does not have.
        var refusal = new LibGit2SharpException(
            "cannot push because a reference that you are trying to update on the remote contains commits that are not present locally.");

        Assert.True(GitWikiService.IsPushRejected(refusal));
        Assert.False(GitWikiService.IsPushRejected(new LibGit2SharpException("failed to resolve path")));
    }

    [Fact]
    public async Task TheListIsEveryPageTheWikiHoldsWithHomeFirst()
    {
        using var wiki = new WikiRemote(("Home.md", "# Home\n\nWelcome."), ("Build.md", "# Build\n\nRun it."));

        var snapshot = await wiki.Service.GetSnapshotAsync("firas", "qalam", "Home", CancellationToken.None);

        Assert.Equal("firas/qalam", snapshot.RepositoryFullName);
        Assert.Equal(new[] { "Home", "Build" }, snapshot.Pages.Select(page => page.PageName));
        Assert.True(snapshot.Pages[0].IsHome);
        Assert.Equal("Home.md", snapshot.Pages[0].FilePath);
        Assert.NotNull(snapshot.Page);
        Assert.Equal("# Home\n\nWelcome.", snapshot.Page!.Markdown);
        Assert.Equal("https://github.com/firas/qalam/wiki/Home", snapshot.Page.WebUrl);
        Assert.False(snapshot.Page.TooLarge);
    }

    [Fact]
    public async Task ACreatedPageIsOnTheRemoteWhenTheCallReturns()
    {
        using var wiki = new WikiRemote(("Home.md", "# Home"));

        var snapshot = await wiki.Service.CreatePageAsync(
            "firas",
            "qalam",
            new WikiPageDraft("Release notes", "# Notes\n\nFirst release."),
            new WikiAuthor("firas"),
            CancellationToken.None);

        // What the screen is handed came from the remote after the push.
        Assert.Equal(new[] { "Home", "Release notes" }, snapshot.Pages.Select(page => page.PageName));
        Assert.Equal("# Notes\n\nFirst release.", snapshot.Page?.Markdown);

        // And the remote itself holds the file, in a commit, not only the working copy that was pushed.
        Assert.Equal("# Notes\n\nFirst release.", wiki.ReadFromRemote("Release-notes.md"));
    }

    [Fact]
    public async Task ASavedPageReplacesItsTextAndLeavesEveryOtherPageAlone()
    {
        using var wiki = new WikiRemote(("Home.md", "# Home"), ("Build.md", "# Build"));

        var saved = await wiki.Service.UpdatePageAsync(
            "firas",
            "qalam",
            new WikiPageEdit("Build", "# Build\n\nRun build.cmd."),
            new WikiAuthor("firas"),
            CancellationToken.None);

        Assert.Equal("# Build\n\nRun build.cmd.", saved.Page?.Markdown);
        Assert.Equal(2, saved.Pages.Count);
        Assert.Equal("# Home", wiki.ReadFromRemote("Home.md"));
        Assert.Equal("# Build\n\nRun build.cmd.", wiki.ReadFromRemote("Build.md"));
    }

    [Fact]
    public async Task ADeletedPageIsGoneFromTheRemoteAndFromTheList()
    {
        using var wiki = new WikiRemote(("Home.md", "# Home"), ("Build.md", "# Build"));

        var after = await wiki.Service.DeletePageAsync(
            "firas",
            "qalam",
            "Build",
            new WikiAuthor("firas"),
            CancellationToken.None);

        Assert.Equal(new[] { "Home" }, after.Pages.Select(page => page.PageName));
        Assert.Null(after.Page);
        Assert.Null(wiki.ReadFromRemote("Build.md"));
    }

    [Fact]
    public async Task ACreateThatWouldOverwriteAPageIsRefusedAndChangesNothing()
    {
        using var wiki = new WikiRemote(("Home.md", "# Home"));

        var failure = await Assert.ThrowsAsync<WikiPageExistsException>(() =>
            wiki.Service.CreatePageAsync(
                "firas",
                "qalam",
                new WikiPageDraft("home", "# Overwritten"),
                new WikiAuthor("firas"),
                CancellationToken.None));

        Assert.Equal("Home", failure.PageName);
        Assert.Equal("# Home", wiki.ReadFromRemote("Home.md"));
    }

    [Fact]
    public async Task AnEditOfAPageThatIsNotThereIsANotFound()
    {
        using var wiki = new WikiRemote(("Home.md", "# Home"));

        var failure = await Assert.ThrowsAsync<GitHubException>(() =>
            wiki.Service.UpdatePageAsync(
                "firas",
                "qalam",
                new WikiPageEdit("Gone", "# Nothing"),
                new WikiAuthor("firas"),
                CancellationToken.None));

        Assert.Equal(GitHubErrorKind.NotFound, failure.Error.Kind);
    }

    [Fact]
    public async Task TheCloneIsDeletedBeforeTheCallReturns()
    {
        using var wiki = new WikiRemote(("Home.md", "# Home"));

        var before = CountClones();

        await wiki.Service.GetSnapshotAsync("firas", "qalam", "Home", CancellationToken.None);

        Assert.Equal(before, CountClones());
    }

    [Fact]
    public async Task AWikiGitHubHasNeverCreatedIsReportedWithTheOneActionThatFixesIt()
    {
        // A directory that exists and holds no repository: libgit2 fails the same way on every platform,
        // and the address is built by Uri so it is a real file URL on Windows and on Linux alike.
        using var nowhere = new TempFolder();

        var service = new GitWikiService(
            new StubTokenProvider(),
            new StubGitHubClient(hasWiki: true),
            (_, _) => new Uri(nowhere.Path).AbsoluteUri);

        var failure = await Assert.ThrowsAsync<WikiUnavailableException>(() =>
            service.GetSnapshotAsync("firas", "qalam", "Home", CancellationToken.None));

        Assert.Equal(WikiUnavailableReason.NotInitialized, failure.Reason);
        Assert.Equal("https://github.com/firas/qalam/wiki", failure.ActionUrl);
    }

    [Fact]
    public async Task AWikiSwitchedOffIsReportedAsADifferentCaseWithADifferentAction()
    {
        using var nowhere = new TempFolder();

        var service = new GitWikiService(
            new StubTokenProvider(),
            new StubGitHubClient(hasWiki: false),
            (_, _) => new Uri(nowhere.Path).AbsoluteUri);

        var failure = await Assert.ThrowsAsync<WikiUnavailableException>(() =>
            service.GetSnapshotAsync("firas", "qalam", "Home", CancellationToken.None));

        Assert.Equal(WikiUnavailableReason.Disabled, failure.Reason);
        Assert.Equal("https://github.com/firas/qalam/settings", failure.ActionUrl);
    }

    [Fact]
    public void TheWikiAddressIsGitHubsOwnAndNotTheApiHost()
    {
        Assert.Equal("https://github.com/firas/qalam.wiki.git", GitWikiService.DefaultWikiUrl("firas", "qalam"));
    }

    private static int CountClones()
    {
        var temp = Path.GetTempPath();

        return Directory.EnumerateDirectories(temp, "GhNvda-wiki-*").Count();
    }

    /// <summary>
    /// A wiki repository on this machine, built the way GitHub builds one: a bare repository whose HEAD is
    /// the branch the pages are on. The service is pointed at it through the address factory, so every clone
    /// and every push is the real thing.
    /// </summary>
    private sealed class WikiRemote : IDisposable
    {
        private readonly string _root;

        public WikiRemote(params (string File, string Text)[] pages)
        {
            _root = Path.Combine(Path.GetTempPath(), "ghnvda-wikiremote-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_root);

            var seed = Path.Combine(_root, "seed");
            Directory.CreateDirectory(seed);

            string branch;

            using (var repository = new Repository(Repository.Init(seed)))
            {
                foreach (var (file, text) in pages)
                {
                    File.WriteAllText(Path.Combine(seed, file), text);
                }

                if (pages.Length > 0)
                {
                    Commands.Stage(repository, pages.Select(page => page.File));
                }

                var signature = new Signature("firas", "firas@users.noreply.github.com", DateTimeOffset.Now);
                repository.Commit("seed", signature, signature);

                branch = repository.Head.FriendlyName;
            }

            Bare = Path.Combine(_root, "repo.wiki.git");

            // A bare clone of the seed: the objects, and a HEAD that already points at the branch the pages
            // are on, which is what a push to it needs.
            Repository.Clone(seed, Bare, new CloneOptions { IsBare = true });

            Service = new GitWikiService(
                new StubTokenProvider(),
                new StubGitHubClient(hasWiki: true),
                (_, _) => Bare);

            Branch = branch;
        }

        public string Bare { get; }

        public string Branch { get; }

        public GitWikiService Service { get; }

        /// <summary>The text the remote holds for one file, read from the branch tip and not from a worktree.</summary>
        public string? ReadFromRemote(string file)
        {
            using var repository = new Repository(Bare);

            var commit = repository.Lookup<Commit>("refs/heads/" + Branch);

            if (commit?.Tree[file]?.Target is not Blob blob)
            {
                return null;
            }

            return blob.GetContentText();
        }

        public void Dispose()
        {
            try
            {
                Directory.Delete(_root, recursive: true);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // A temp folder left behind is the test machine's problem, not the assertion's.
            }
        }
    }

    /// <summary>
    /// The one REST call the wiki service makes: the repository's own record, which says whether its wiki is
    /// switched on. Everything else the service does is git, and git needs no client.
    /// </summary>
    private sealed class StubGitHubClient : IGitHubClient
    {
        private readonly bool _hasWiki;

        public StubGitHubClient(bool hasWiki) => _hasWiki = hasWiki;

        public RateLimitSnapshot RateLimit => RateLimitSnapshot.Unknown;

        public ConnectionStatus Connection => ConnectionStatus.Unknown;

        public Task<T> QueryAsync<T>(string query, object? variables, CancellationToken ct) =>
            throw new NotSupportedException("The wiki service makes no GraphQL call.");

        public Task<T> SendAsync<T>(HttpMethod method, string path, object? body, CancellationToken ct) =>
            throw new NotSupportedException("The wiki service writes with git, not with REST.");

        public Task<T> GetAsync<T>(string path, IReadOnlyDictionary<string, string?>? query, CancellationToken ct)
        {
            Assert.StartsWith("repos/firas/qalam", path, StringComparison.Ordinal);

            var payload = JsonSerializer.Serialize(new { has_wiki = _hasWiki });

            return Task.FromResult(JsonSerializer.Deserialize<T>(payload)!);
        }
    }
}
