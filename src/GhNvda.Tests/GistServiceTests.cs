using System.Net;
using GhNvda.Contracts.Models;
using GhNvda.Services.Api;
using GhNvda.Services.Gists;
using Xunit;

namespace GhNvda.Tests;

/// <summary>
/// The gist surface: the list and its paging, one gist with its files, and the two writes. The tests hold the
/// two things a wrong gist edit would cost: an edit that sends a file it did not change, and a file GitHub
/// truncated being read as if it were whole.
/// </summary>
public class GistServiceTests
{
    private const string ListReply = """
    [
      {"id":"aa5a315d61ae9438b18d","description":"RTL notes","public":true,
       "html_url":"https://gist.github.com/firas/aa5a315d61ae9438b18d",
       "created_at":"2026-12-10T10:00:00Z","updated_at":"2026-12-21T10:00:00Z","comments":2,
       "owner":{"login":"firas"},
       "files":{"rtl.cs":{"filename":"rtl.cs","size":56,"type":"text/plain","language":"C#"},
                "notes.md":{"filename":"notes.md","size":64,"type":"text/markdown","language":"Markdown"}}},
      {"id":"bb5a315d61ae9438b18e","description":null,"public":false,
       "html_url":"https://gist.github.com/firas/bb5a315d61ae9438b18e",
       "created_at":"2026-11-01T10:00:00Z","updated_at":"2026-11-01T10:00:00Z","comments":0,
       "owner":{"login":"firas"},
       "files":{"cleanup.ps1":{"filename":"cleanup.ps1","size":120,"type":"text/plain","language":"PowerShell"}}}
    ]
    """;

    private const string DetailReply = """
    {"id":"aa5a315d61ae9438b18d","description":"RTL notes","public":true,
     "html_url":"https://gist.github.com/firas/aa5a315d61ae9438b18d",
     "created_at":"2026-12-10T10:00:00Z","updated_at":"2026-12-21T10:00:00Z","comments":2,
     "owner":{"login":"firas"},
     "files":{
       "rtl.cs":{"filename":"rtl.cs","size":56,"type":"text/plain","language":"C#",
                 "content":"Rtl.Apply(window);\n","truncated":false,
                 "raw_url":"https://gist.githubusercontent.com/firas/aa5a/raw/rtl.cs"},
       "big.json":{"filename":"big.json","size":2000000,"type":"application/json","language":"JSON",
                   "content":"{\"part\":1}","truncated":true,
                   "raw_url":"https://gist.githubusercontent.com/firas/aa5a/raw/big.json"}
     }}
    """;

    [Fact]
    public async Task List_MapsEveryRowAndCountsItsFilesWithoutReadingThem()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.OK, ListReply);

        var page = await service.GetGistsAsync(PagedRequest.First, CancellationToken.None);

        Assert.Equal(2, page.Items.Count);
        Assert.Null(page.NextCursor);

        var first = page.Items[0];
        Assert.Equal("aa5a315d61ae9438b18d", first.Id);
        Assert.Equal("RTL notes", first.Description);
        Assert.True(first.Public);
        Assert.Equal(2, first.FileCount);
        Assert.Equal("firas", first.OwnerLogin);

        Assert.False(page.Items[1].Public);
        Assert.Equal(1, page.Items[1].FileCount);
    }

    [Fact]
    public async Task List_OffersNoNextPageWhenThePageCameBackShort()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.OK, ListReply);

        var page = await service.GetGistsAsync(new PagedRequest(5), CancellationToken.None);

        // Two rows came back for a page of five, so this is the last page and no empty request follows.
        Assert.Null(page.NextCursor);
        Assert.Equal(0, page.TotalCount);
    }

    [Fact]
    public async Task List_AsksForTheDocumentedPageAndSize()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.OK, ListReply);

        await service.GetGistsAsync(new PagedRequest(30, "2"), CancellationToken.None);

        var query = Uri.UnescapeDataString(Assert.Single(handler.Requests).Uri.Query);
        Assert.Contains("per_page=30", query, StringComparison.Ordinal);
        Assert.Contains("page=2", query, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Detail_CarriesEachFilesTextAndWhetherGitHubTruncatedIt()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.OK, DetailReply);

        var gist = await service.GetGistAsync("aa5a315d61ae9438b18d", CancellationToken.None);

        Assert.Equal(2, gist.Files.Count);
        Assert.Equal(2, gist.CommentCount);

        var code = gist.Files[0];
        Assert.Equal("rtl.cs", code.Name);
        Assert.Equal("Rtl.Apply(window);\n", code.Content);
        Assert.False(code.Truncated);
        Assert.Equal("C#", code.Language);

        Assert.True(gist.Files[1].Truncated);
    }

    [Fact]
    public async Task Create_SendsOneNamedFileAndThePublicFlag()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.Created, DetailReply);

        var created = await service.CreateGistAsync(
            new GistDraft("RTL notes", true, "rtl.cs", "Rtl.Apply(window);"),
            CancellationToken.None);

        Assert.Equal("aa5a315d61ae9438b18d", created.Id);

        var body = Assert.Single(handler.Requests).Body!;
        Assert.Equal(HttpMethod.Post, handler.Requests[0].Method);
        Assert.Contains("\"description\":\"RTL notes\"", body, StringComparison.Ordinal);
        Assert.Contains("\"public\":true", body, StringComparison.Ordinal);
        Assert.Contains("\"rtl.cs\":{\"content\":\"Rtl.Apply(window);\"}", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Create_WithNoFileNameIsRefusedBeforeAnyRequest()
    {
        var (service, handler) = Create();

        var failure = await Assert.ThrowsAsync<GitHubException>(() =>
            service.CreateGistAsync(new GistDraft("d", true, "  ", "text"), CancellationToken.None));

        Assert.Equal(GitHubErrorKind.Validation, failure.Error.Kind);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task Create_WithNoContentIsRefusedBeforeAnyRequest()
    {
        var (service, handler) = Create();

        var failure = await Assert.ThrowsAsync<GitHubException>(() =>
            service.CreateGistAsync(new GistDraft("d", false, "notes.md", " "), CancellationToken.None));

        Assert.Equal(GitHubErrorKind.Validation, failure.Error.Kind);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task AnEditOfTheDescriptionOnlySendsNoFileAtAll()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.OK, DetailReply);

        await service.UpdateGistAsync(
            new GistEdit("aa5a315d61ae9438b18d", "A better description", null, null),
            CancellationToken.None);

        var request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Patch, request.Method);
        Assert.Contains("\"description\":\"A better description\"", request.Body!, StringComparison.Ordinal);

        // No files member at all: a description edit must not rewrite a file it never read.
        Assert.DoesNotContain("\"files\"", request.Body!, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AnEditOfOneFileSendsThatFileAndLeavesTheDescriptionAlone()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.OK, DetailReply);

        await service.UpdateGistAsync(
            new GistEdit("aa5a315d61ae9438b18d", null, "rtl.cs", "Rtl.Apply(window); // changed"),
            CancellationToken.None);

        var body = Assert.Single(handler.Requests).Body!;
        Assert.DoesNotContain("\"description\"", body, StringComparison.Ordinal);
        Assert.Contains("\"rtl.cs\":{\"content\":\"Rtl.Apply(window); // changed\"}", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AnEditThatNamesNothingIsRefusedBeforeAnyRequest()
    {
        var (service, handler) = Create();

        var failure = await Assert.ThrowsAsync<GitHubException>(() =>
            service.UpdateGistAsync(new GistEdit("aa5a", null, null, null), CancellationToken.None));

        Assert.Equal(GitHubErrorKind.Validation, failure.Error.Kind);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task AnEditOfAFileWithNoContentIsRefusedBeforeAnyRequest()
    {
        var (service, handler) = Create();

        var failure = await Assert.ThrowsAsync<GitHubException>(() =>
            service.UpdateGistAsync(new GistEdit("aa5a", null, "rtl.cs", "   "), CancellationToken.None));

        Assert.Equal(GitHubErrorKind.Validation, failure.Error.Kind);
        Assert.Empty(handler.Requests);
    }

    private static (GitHubGistService Service, StubHttpMessageHandler Handler) Create()
    {
        var handler = new StubHttpMessageHandler();
        var logger = new FakeLogger();
        var clock = new MutableClock();

        var client = new GitHubApiClient(
            new StubTokenProvider(),
            new FakeRunner(logger),
            logger,
            new GitHubApiOptions { ApiBaseUrl = "https://api.example.test/" },
            handler,
            new RecordingDelay(clock).Delay,
            clock.Read);

        return (new GitHubGistService(client), handler);
    }
}
