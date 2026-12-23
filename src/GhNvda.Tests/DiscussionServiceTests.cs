using System.Net;
using GhNvda.Contracts.Models;
using GhNvda.Services.Api;
using GhNvda.Services.Discussions;
using Xunit;

namespace GhNvda.Tests;

/// <summary>
/// The discussion surface: what a list asks GitHub for, what a reply of GitHub's becomes, how a thread is
/// flattened, and what the two writes send. Every test drives the real service over the stub transport, so a
/// green run proves the document and the mapping, not the network.
/// </summary>
public class DiscussionServiceTests
{
    private const string CategoriesReply = """
    {"data":{"repository":{"discussionCategories":{"nodes":[
      {"id":"D_cat1","name":"Announcements","emoji":"📣","description":"What maintainers post","isAnswerable":false},
      {"id":"D_cat2","name":"Q&A","emoji":"🙏","description":null,"isAnswerable":true}
    ]}}}}
    """;

    private const string ListReply = """
    {"data":{"repository":{"discussions":{"totalCount":2,"pageInfo":{"hasNextPage":true,"endCursor":"c2"},"nodes":[
      {"number":7,"title":"Release plan","category":{"name":"Announcements"},"author":{"login":"firas"},
       "createdAt":"2026-12-20T10:00:00Z","updatedAt":"2026-12-22T10:00:00Z","isAnswered":false,"locked":false,
       "comments":{"totalCount":4}},
      {"number":6,"title":"How do I set the direction","category":{"name":"Q&A"},"author":{"login":"layla"},
       "createdAt":"2026-12-18T10:00:00Z","updatedAt":"2026-12-21T10:00:00Z","isAnswered":true,"locked":true,
       "comments":{"totalCount":6}}
    ]}}}}
    """;

    private const string DetailReply = """
    {"data":{"repository":{"discussion":{
      "id":"D_kw1","number":7,"title":"Release plan","body":"What ships next.","url":"https://github.com/o/r/discussions/7",
      "createdAt":"2026-12-20T10:00:00Z","updatedAt":"2026-12-22T10:00:00Z","isAnswered":false,"locked":false,
      "viewerCanUpdate":true,"category":{"name":"Announcements"},"author":{"login":"firas"},
      "comments":{"totalCount":3,"pageInfo":{"hasNextPage":false,"endCursor":null},"nodes":[
        {"id":"DC_1","body":"Export the log.","createdAt":"2026-12-21T10:00:00Z","isAnswer":false,"viewerDidAuthor":false,
         "author":{"login":"layla"},"replyTo":null,
         "replies":{"totalCount":1,"nodes":[
           {"id":"DC_2","body":"It is planned.","createdAt":"2026-12-21T12:00:00Z","isAnswer":false,"viewerDidAuthor":true,
            "author":{"login":"firas"},"replyTo":{"id":"DC_1","author":{"login":"layla"}},"replies":{"totalCount":0,"nodes":[]}}
         ]}},
        {"id":"DC_3","body":"Does it include discussions?","createdAt":"2026-12-22T09:00:00Z","isAnswer":false,
         "viewerDidAuthor":false,"author":{"login":"omar"},"replyTo":null,"replies":{"totalCount":0,"nodes":[]}}
      ]}
    }}}}
    """;

    [Fact]
    public async Task Categories_MapEveryNodeAndKeepGitHubsOwnOrder()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.OK, CategoriesReply);

        var categories = await service.GetCategoriesAsync("o", "r", CancellationToken.None);

        Assert.Equal(2, categories.Count);
        Assert.Equal("D_cat1", categories[0].Id);
        Assert.Equal("Announcements", categories[0].Name);
        Assert.False(categories[0].IsAnswerable);
        Assert.True(categories[1].IsAnswerable);
        Assert.Null(categories[1].Description);
    }

    [Fact]
    public async Task Categories_AskTheDocumentedConnection()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.OK, CategoriesReply);

        await service.GetCategoriesAsync("o", "r", CancellationToken.None);

        var request = Assert.Single(handler.Requests);
        Assert.Equal("https://api.example.test/graphql", request.Uri.GetLeftPart(UriPartial.Path));
        Assert.Contains("discussionCategories", request.Body!, StringComparison.Ordinal);
        Assert.Contains("\"owner\":\"o\"", request.Body!, StringComparison.Ordinal);
    }

    [Fact]
    public async Task List_MapsEveryRowAndCarriesTheCursor()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.OK, ListReply);

        var page = await service.GetDiscussionsAsync("o", "r", DiscussionQuery.First, CancellationToken.None);

        Assert.Equal(2, page.Items.Count);
        Assert.Equal(2, page.TotalCount);
        Assert.Equal("c2", page.NextCursor);

        var first = page.Items[0];
        Assert.Equal(7, first.Number);
        Assert.Equal("Release plan", first.Title);
        Assert.Equal("Announcements", first.CategoryName);
        Assert.Equal("firas", first.AuthorLogin);
        Assert.Equal(4, first.CommentCount);
        Assert.False(first.IsAnswered);

        Assert.True(page.Items[1].IsAnswered);
        Assert.True(page.Items[1].Locked);
    }

    [Fact]
    public async Task List_PutsTheCategoryAndTheOrderIntoTheDocument()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.OK, ListReply);

        var query = new DiscussionQuery(DiscussionSort.Newest, "D_cat2", PagedRequest.First);
        await service.GetDiscussionsAsync("o", "r", query, CancellationToken.None);

        var body = Assert.Single(handler.Requests).Body!;
        Assert.Contains("\"categoryId\":\"D_cat2\"", body, StringComparison.Ordinal);
        Assert.Contains("field: CREATED_AT", body, StringComparison.Ordinal);
        Assert.DoesNotContain("__ORDER_FIELD__", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task List_WithNoCategorySendsNoCategoryAtAll()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.OK, ListReply);

        await service.GetDiscussionsAsync("o", "r", DiscussionQuery.First, CancellationToken.None);

        var body = Assert.Single(handler.Requests).Body!;
        Assert.Contains("\"categoryId\":null", body, StringComparison.Ordinal);
        Assert.Contains("field: UPDATED_AT", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Detail_FlattensTheThreadInReadingOrderWithEachReplyAfterItsParent()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.OK, DetailReply);

        var detail = await service.GetDiscussionAsync("o", "r", 7, CancellationToken.None);

        Assert.NotNull(detail);
        Assert.Equal("D_kw1", detail!.Id);
        Assert.Equal(3, detail.TotalCommentCount);
        Assert.Equal(3, detail.Comments.Count);

        // The reply follows its parent, and the second top-level comment follows the reply.
        Assert.Equal(new[] { "DC_1", "DC_2", "DC_3" }, detail.Comments.Select(comment => comment.Id));

        var reply = detail.Comments[1];
        Assert.Equal("DC_1", reply.ReplyToId);
        Assert.Equal("layla", reply.ReplyToAuthor);
        Assert.Equal(0, reply.HiddenReplies);
    }

    [Fact]
    public async Task Detail_AsksForRepliesAndReportsTheCountItDidNotGet()
    {
        var (service, handler) = Create();

        // A comment whose replies GitHub counts but does not return: the count has to reach the reader.
        handler.Reply(HttpStatusCode.OK, """
        {"data":{"repository":{"discussion":{
          "id":"D_kw1","number":7,"title":"T","body":"B","url":"u","createdAt":"2026-12-20T10:00:00Z",
          "updatedAt":"2026-12-22T10:00:00Z","isAnswered":false,"locked":false,"viewerCanUpdate":false,
          "category":{"name":"C"},"author":{"login":"firas"},
          "comments":{"totalCount":25,"pageInfo":{"hasNextPage":false,"endCursor":null},"nodes":[
            {"id":"DC_1","body":"x","createdAt":"2026-12-21T10:00:00Z","isAnswer":false,"viewerDidAuthor":false,
             "author":{"login":"layla"},"replyTo":null,"replies":{"totalCount":25,"nodes":[]}}
          ]}
        }}}}
        """);

        var detail = await service.GetDiscussionAsync("o", "r", 7, CancellationToken.None);

        Assert.NotNull(detail);
        var only = Assert.Single(detail!.Comments);
        Assert.Equal(25, only.HiddenReplies);
    }

    [Fact]
    public async Task Detail_OfADiscussionGitHubDoesNotReturnIsNull()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.OK, """{"data":{"repository":{"discussion":null}}}""");

        var detail = await service.GetDiscussionAsync("o", "r", 404, CancellationToken.None);

        Assert.Null(detail);
    }

    [Fact]
    public async Task Create_ReadsTheRepositoryIdFirstAndThenSendsTheDocumentedInput()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.OK, """{"data":{"repository":{"id":"R_1"}}}""");
        handler.Reply(HttpStatusCode.OK, """
        {"data":{"createDiscussion":{"discussion":{"number":9,"url":"https://github.com/o/r/discussions/9"}}}}
        """);

        var created = await service.CreateDiscussionAsync(
            "o",
            "r",
            new NewDiscussionDraft("D_cat1", "Title", "Body"),
            CancellationToken.None);

        Assert.Equal(9, created.Number);
        Assert.Equal("https://github.com/o/r/discussions/9", created.Url);
        Assert.Equal(2, handler.Requests.Count);

        Assert.Contains("repository(owner: $owner, name: $name)", handler.Requests[0].Body!, StringComparison.Ordinal);
        Assert.Contains("mutation CreateDiscussion", handler.Requests[1].Body!, StringComparison.Ordinal);
        Assert.Contains("\"repositoryId\":\"R_1\"", handler.Requests[1].Body!, StringComparison.Ordinal);
        Assert.Contains("\"categoryId\":\"D_cat1\"", handler.Requests[1].Body!, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Create_WithNoCategoryIsRefusedBeforeAnyRequest()
    {
        var (service, handler) = Create();

        var failure = await Assert.ThrowsAsync<GitHubException>(() => service.CreateDiscussionAsync(
            "o",
            "r",
            new NewDiscussionDraft(" ", "Title", "Body"),
            CancellationToken.None));

        Assert.Equal(GitHubErrorKind.Validation, failure.Error.Kind);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task Create_WithNoBodyIsRefusedBeforeAnyRequest()
    {
        var (service, handler) = Create();

        var failure = await Assert.ThrowsAsync<GitHubException>(() => service.CreateDiscussionAsync(
            "o",
            "r",
            new NewDiscussionDraft("D_cat1", "Title", "  "),
            CancellationToken.None));

        Assert.Equal(GitHubErrorKind.Validation, failure.Error.Kind);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task Comment_SendsTheDiscussionIdAndNoReplyWhenThereIsNone()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.OK, """
        {"data":{"addDiscussionComment":{"comment":{"id":"DC_new","url":"https://github.com/o/r/discussions/7#c"}}}}
        """);

        var created = await service.AddCommentAsync("D_kw1", "A comment", null, CancellationToken.None);

        Assert.Equal("DC_new", created.Id);

        var body = Assert.Single(handler.Requests).Body!;
        Assert.Contains("mutation AddDiscussionComment", body, StringComparison.Ordinal);
        Assert.Contains("\"discussionId\":\"D_kw1\"", body, StringComparison.Ordinal);
        Assert.Contains("\"replyToId\":null", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Comment_ToACommentCarriesItsIdAsTheReplyTarget()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.OK, """
        {"data":{"addDiscussionComment":{"comment":{"id":"DC_new","url":"u"}}}}
        """);

        await service.AddCommentAsync("D_kw1", "A reply", "DC_1", CancellationToken.None);

        Assert.Contains("\"replyToId\":\"DC_1\"", Assert.Single(handler.Requests).Body!, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Comment_WithNoBodyIsRefusedBeforeAnyRequest()
    {
        var (service, handler) = Create();

        var failure = await Assert.ThrowsAsync<GitHubException>(() =>
            service.AddCommentAsync("D_kw1", "   ", null, CancellationToken.None));

        Assert.Equal(GitHubErrorKind.Validation, failure.Error.Kind);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task AWriteIsNeverRetried()
    {
        // A retried mutation is a second discussion or a second comment, so a 502 must not be repeated.
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.BadGateway, """{"message":"bad gateway"}""");

        await Assert.ThrowsAsync<GitHubException>(() =>
            service.AddCommentAsync("D_kw1", "A comment", null, CancellationToken.None));

        Assert.Single(handler.Requests);
    }

    private static (GitHubDiscussionService Service, StubHttpMessageHandler Handler) Create()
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

        return (new GitHubDiscussionService(client), handler);
    }
}
