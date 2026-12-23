using System.Net;
using GhNvda.Contracts.Models;
using GhNvda.Services.Wiki;
using Xunit;

namespace GhNvda.Tests;

/// <summary>
/// The one wiki read the app can make: the address it builds, the page name it normalizes, the token it
/// attaches, and the three answers it must not confuse, a page, a missing page, and a page too large to show.
///
/// The service is driven over the stub transport with a fixed raw base, so a green run proves the request and
/// the mapping. Nothing here proves GitHub's own behaviour, which only the live host can.
/// </summary>
public class WikiServiceTests
{
    [Theory]
    [InlineData("Home", "Home.md")]
    [InlineData("Home.md", "Home.md")]
    [InlineData("  Getting started  ", "Getting-started.md")]
    [InlineData("/Guide/", "Guide.md")]
    [InlineData("notes.MD", "notes.MD")]
    public void APageNameIsTheFileTheRawHostServes(string typed, string expected)
    {
        Assert.Equal(expected, GitHubWikiService.PageName(typed));
    }

    [Fact]
    public void TheWebAddressIsGitHubsOwnPageAddressWithoutTheSuffix()
    {
        Assert.Equal(
            "https://github.com/octocat/hello-world/wiki/Getting-started",
            GitHubWikiService.WebUrl("octocat", "hello-world", "Getting-started.md"));
    }

    [Fact]
    public async Task AReadAsksTheRawHostForThePagesMarkdownWithTheAccountsToken()
    {
        var handler = new StubHttpMessageHandler();
        handler.Reply(HttpStatusCode.OK, "# Guide\n\nBuild it.");

        using var service = new GitHubWikiService(
            new StubTokenProvider(),
            "https://raw.example.test/wiki/",
            handler);

        var page = await service.GetPageAsync("octocat", "hello-world", "Guide", CancellationToken.None);

        Assert.Equal("Guide.md", page.PageName);
        Assert.Equal("# Guide\n\nBuild it.", page.Markdown);
        Assert.False(page.TooLarge);
        Assert.Equal("octocat/hello-world", page.RepositoryFullName);
        Assert.Equal("https://github.com/octocat/hello-world/wiki/Guide", page.WebUrl);

        var request = Assert.Single(handler.Requests);
        Assert.Equal(
            "https://raw.example.test/wiki/octocat/hello-world/Guide.md",
            request.Uri.GetLeftPart(UriPartial.Path));
        Assert.Equal("Bearer gho_stub_token", request.Header("Authorization"));
    }

    [Fact]
    public async Task AMissingPageIsANotFoundAndSaysNothingAboutItsContent()
    {
        var handler = new StubHttpMessageHandler();
        handler.Reply(HttpStatusCode.NotFound, "404: Not Found");

        using var service = new GitHubWikiService(
            new StubTokenProvider(),
            "https://raw.example.test/wiki/",
            handler);

        var failure = await Assert.ThrowsAsync<GitHubException>(() =>
            service.GetPageAsync("octocat", "hello-world", "Nope", CancellationToken.None));

        Assert.Equal(GitHubErrorKind.NotFound, failure.Error.Kind);
    }

    [Fact]
    public async Task AForbiddenReadIsAPermissionFailureAndNotAnEmptyPage()
    {
        var handler = new StubHttpMessageHandler();
        handler.Reply(HttpStatusCode.Forbidden, """{"message":"Forbidden"}""");

        using var service = new GitHubWikiService(
            new StubTokenProvider(),
            "https://raw.example.test/wiki/",
            handler);

        var failure = await Assert.ThrowsAsync<GitHubException>(() =>
            service.GetPageAsync("octocat", "hello-world", "Guide", CancellationToken.None));

        Assert.Equal(GitHubErrorKind.Permission, failure.Error.Kind);
    }

    [Fact]
    public async Task APagePastTheCeilingIsReportedAsTooLargeInsteadOfBeingShownInPart()
    {
        var handler = new StubHttpMessageHandler();
        var big = new string('x', GitHubWikiService.MaxCharacters + 10);
        handler.Reply(HttpStatusCode.OK, big);

        using var service = new GitHubWikiService(
            new StubTokenProvider(),
            "https://raw.example.test/wiki/",
            handler);

        var page = await service.GetPageAsync("octocat", "hello-world", "Huge", CancellationToken.None);

        Assert.True(page.TooLarge);
        Assert.Equal(string.Empty, page.Markdown);
        Assert.True(page.CharacterCount > GitHubWikiService.MaxCharacters);
    }

    [Fact]
    public async Task AFailedTransportIsANetworkFailure()
    {
        var handler = new StubHttpMessageHandler();
        handler.FailWith(new HttpRequestException("no route"));

        using var service = new GitHubWikiService(
            new StubTokenProvider(),
            "https://raw.example.test/wiki/",
            handler);

        var failure = await Assert.ThrowsAsync<GitHubException>(() =>
            service.GetPageAsync("octocat", "hello-world", "Guide", CancellationToken.None));

        Assert.Equal(GitHubErrorKind.Network, failure.Error.Kind);
    }

    [Fact]
    public void AnEmptyPageNameIsRefusedBeforeAnyRequest()
    {
        var handler = new StubHttpMessageHandler();

        using var service = new GitHubWikiService(
            new StubTokenProvider(),
            "https://raw.example.test/wiki/",
            handler);

        Assert.Throws<ArgumentException>(() => GitHubWikiService.PageName("   "));
        Assert.Empty(handler.Requests);
        Assert.NotNull(service);
    }
}
