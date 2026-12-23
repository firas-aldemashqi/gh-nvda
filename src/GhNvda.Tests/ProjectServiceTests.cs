using System.Net;
using GhNvda.Contracts.Models;
using GhNvda.Services.Api;
using GhNvda.Services.Projects;
using Xunit;

namespace GhNvda.Tests;

/// <summary>
/// The project surface: which connection the list reads, what a project's own query asks for, and how an
/// item's content and field values become the words a reader hears. The last one matters most: a value this
/// build cannot read must be left out rather than shown empty.
/// </summary>
public class ProjectServiceTests
{
    private const string ProjectsReply = """
    {"data":{"repository":{"projectsV2":{"totalCount":2,"pageInfo":{"hasNextPage":false,"endCursor":null},"nodes":[
      {"id":"PVT_1","number":3,"title":"0.4 plan","closed":false,"public":false,
       "updatedAt":"2026-12-22T10:00:00Z","url":"https://github.com/users/firas/projects/3","items":{"totalCount":6}},
      {"id":"PVT_2","number":2,"title":"Screen reader fixes","closed":true,"public":true,
       "updatedAt":"2026-11-30T10:00:00Z","url":"https://github.com/users/firas/projects/2","items":{"totalCount":11}}
    ]}}}}
    """;

    private const string ProjectReply = """
    {"data":{"node":{
      "id":"PVT_1","number":3,"title":"0.4 plan","closed":false,"public":false,
      "shortDescription":"What ships next","url":"https://github.com/users/firas/projects/3",
      "viewerCanUpdate":false,"items":{"totalCount":6},
      "fields":{"nodes":[{"name":"Status"},{"name":"Priority"},{"name":null}]}
    }}}
    """;

    private const string ItemsReply = """
    {"data":{"node":{"items":{"totalCount":3,"pageInfo":{"hasNextPage":true,"endCursor":"i3"},"nodes":[
      {"id":"PVTI_1","type":"ISSUE","isArchived":false,"updatedAt":"2026-12-22T10:00:00Z",
       "content":{"number":41,"title":"Export the log","state":"OPEN"},
       "fieldValues":{"nodes":[
         {"text":null,"number":null,"date":null,"name":"In progress","field":{"name":"Status"}},
         {"text":null,"number":3,"date":null,"name":null,"field":{"name":"Priority"}},
         {"text":null,"number":null,"date":"2026-12-31","name":null,"field":{"name":"Due"}},
         {"text":"note","number":null,"date":null,"name":null,"field":{"name":null}}
       ]}},
      {"id":"PVTI_2","type":"DRAFT_ISSUE","isArchived":true,"updatedAt":"2026-12-20T10:00:00Z",
       "content":{"title":"Review with NVDA"},
       "fieldValues":{"nodes":[]}},
      {"id":"PVTI_3","type":"REDACTED","isArchived":false,"updatedAt":"2026-12-19T10:00:00Z",
       "content":null,"fieldValues":{"nodes":[]}}
    ]}}}}
    """;

    [Fact]
    public async Task List_ReadsTheRepositoriesOwnProjectsConnection()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.OK, ProjectsReply);

        var page = await service.GetProjectsAsync("o", "r", PagedRequest.First, CancellationToken.None);

        Assert.Equal(2, page.Items.Count);
        Assert.Equal(2, page.TotalCount);
        Assert.Null(page.NextCursor);

        var first = page.Items[0];
        Assert.Equal("PVT_1", first.Id);
        Assert.Equal(3, first.Number);
        Assert.Equal(ProjectState.Open, first.State);
        Assert.False(first.Public);
        Assert.Equal(6, first.ItemCount);

        Assert.Equal(ProjectState.Closed, page.Items[1].State);
        Assert.True(page.Items[1].Public);

        Assert.Contains("projectsV2", Assert.Single(handler.Requests).Body!, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Project_ReadsTheFieldsItsBoardDefinesAndSkipsOneWithNoName()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.OK, ProjectReply);

        var project = await service.GetProjectAsync("PVT_1", CancellationToken.None);

        Assert.NotNull(project);
        Assert.Equal("0.4 plan", project!.Title);
        Assert.Equal("What ships next", project.ShortDescription);
        Assert.Equal(6, project.ItemCount);
        Assert.False(project.ViewerCanUpdate);
        Assert.Equal(new[] { "Status", "Priority" }, project.FieldNames);
    }

    [Fact]
    public async Task Project_ThatGitHubDoesNotReturnIsNull()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.OK, """{"data":{"node":null}}""");

        Assert.Null(await service.GetProjectAsync("PVT_missing", CancellationToken.None));
    }

    [Fact]
    public async Task Items_MapTheThreeContentKindsAndReadTheFourFieldValueKinds()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.OK, ItemsReply);

        var page = await service.GetItemsAsync("PVT_1", PagedRequest.First, CancellationToken.None);

        Assert.Equal(3, page.Items.Count);
        Assert.Equal("i3", page.NextCursor);

        var issue = page.Items[0];
        Assert.Equal(ProjectItemKind.Issue, issue.Kind);
        Assert.Equal(41, issue.Number);
        Assert.Equal("Export the log", issue.Title);
        Assert.Equal("OPEN", issue.State);

        // Three values read, and the fourth left out because its field has no name.
        Assert.Equal(3, issue.Fields.Count);
        Assert.Equal("Status", issue.Fields[0].Name);
        Assert.Equal("In progress", issue.Fields[0].Value);
        Assert.Equal("Priority", issue.Fields[1].Name);
        Assert.Equal("3", issue.Fields[1].Value);
        Assert.Equal("Due", issue.Fields[2].Name);

        var draft = page.Items[1];
        Assert.Equal(ProjectItemKind.DraftIssue, draft.Kind);
        Assert.Null(draft.Number);
        Assert.True(draft.IsArchived);
        Assert.Empty(draft.Fields);

        Assert.Equal(ProjectItemKind.Redacted, page.Items[2].Kind);
    }

    [Fact]
    public async Task Items_AskForTheContentUnionAndTheFieldValues()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.OK, ItemsReply);

        await service.GetItemsAsync("PVT_1", PagedRequest.First, CancellationToken.None);

        var body = Assert.Single(handler.Requests).Body!;
        Assert.Contains("... on Issue", body, StringComparison.Ordinal);
        Assert.Contains("... on PullRequest", body, StringComparison.Ordinal);
        Assert.Contains("... on DraftIssue", body, StringComparison.Ordinal);
        Assert.Contains("ProjectV2ItemFieldSingleSelectValue", body, StringComparison.Ordinal);
        Assert.Contains("\"projectId\":\"PVT_1\"", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Items_ReadADateFieldAsTheAppsOwnDateWordingAndNotAsAnIsoString()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.OK, ItemsReply);

        var page = await service.GetItemsAsync("PVT_1", PagedRequest.First, CancellationToken.None);

        var expected = GhNvda.Contracts.Formatting.DateText.FormatDate(
            new DateTimeOffset(2026, 12, 31, 0, 0, 0, TimeSpan.Zero));

        Assert.Equal(expected, page.Items[0].Fields[2].Value);
        Assert.DoesNotContain("T00:00", page.Items[0].Fields[2].Value, StringComparison.Ordinal);
    }

    private static (GitHubProjectService Service, StubHttpMessageHandler Handler) Create()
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

        return (new GitHubProjectService(client), handler);
    }
}
