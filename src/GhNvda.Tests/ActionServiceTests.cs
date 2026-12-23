using System.Net;
using GhNvda.Contracts.Localization;
using GhNvda.Contracts.Models;
using GhNvda.Services.Actions;
using GhNvda.Services.Api;
using Xunit;

namespace GhNvda.Tests;

/// <summary>
/// The Actions surface: the runs GitHub reports, the run with its jobs and steps, and the one thing a
/// screen-reader user needs from it, the state of a run in words rather than the token GitHub sent.
/// </summary>
public class ActionServiceTests
{
    private const string RunsReply = """
    {"total_count":45,"workflow_runs":[
      {"id":9001,"name":"CI","run_number":12,"run_attempt":2,"head_branch":"main","head_sha":"abc1234def","event":"push","status":"completed","conclusion":"success","created_at":"2026-12-22T09:00:00Z","updated_at":"2026-12-22T09:05:00Z"},
      {"id":9002,"name":"Release","run_number":3,"run_attempt":1,"head_branch":"release/1.0","head_sha":"def5678","event":"workflow_dispatch","status":"in_progress","conclusion":null,"created_at":"2026-12-22T10:00:00Z"}
    ]}
    """;

    private const string RunReply = """
    {"id":9001,"name":"CI","run_number":12,"run_attempt":2,"head_branch":"main","head_sha":"abc1234def","event":"push","status":"completed","conclusion":"success","created_at":"2026-12-22T09:00:00Z","updated_at":"2026-12-22T09:05:00Z"}
    """;

    private const string JobsReply = """
    {"total_count":2,"jobs":[
      {"id":1,"name":"build","status":"completed","conclusion":"success","started_at":"2026-12-22T09:00:00Z","completed_at":"2026-12-22T09:04:00Z","steps":[
        {"number":1,"name":"Set up job","status":"completed","conclusion":"success"},
        {"number":2,"name":"Run tests","status":"completed","conclusion":"failure"}
      ]},
      {"id":2,"name":"deploy","status":"queued","conclusion":null,"steps":[]}
    ]}
    """;

    [Fact]
    public async Task TheRunList_IsMappedFieldByField()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.OK, RunsReply);

        var page = await service.GetRunsAsync("octocat", "hello-world", new PagedRequest(2), CancellationToken.None);

        Assert.Equal(2, page.Items.Count);
        Assert.Equal(45, page.TotalCount);
        Assert.Equal("2", page.NextCursor);

        var first = page.Items[0];
        Assert.Equal(9001, first.Id);
        Assert.Equal("CI", first.WorkflowName);
        Assert.Equal(12, first.RunNumber);
        Assert.Equal("main", first.HeadBranch);
        Assert.Equal("push", first.Event);
        Assert.Equal("completed", first.Status);
        Assert.Equal("success", first.Conclusion);
        Assert.Equal(DateTimeOffset.Parse("2026-12-22T09:00:00Z"), first.CreatedAt);
    }

    [Fact]
    public async Task TheLastPage_OffersNoNextPage()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.OK, """
        {"total_count":2,"workflow_runs":[
          {"id":1,"name":"CI","run_number":1,"head_branch":"main","event":"push","status":"completed","conclusion":"success","created_at":"2026-12-22T09:00:00Z"}
        ]}
        """);

        var page = await service.GetRunsAsync("octocat", "hello-world", PagedRequest.First, CancellationToken.None);

        Assert.Null(page.NextCursor);
    }

    [Fact]
    public async Task TheSecondPageIsAskedForByNumber()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.OK, RunsReply);

        await service.GetRunsAsync("octocat", "hello-world", new PagedRequest(50, "2"), CancellationToken.None);

        Assert.Contains("page=2", handler.Requests[0].Uri.Query, StringComparison.Ordinal);
        Assert.Contains("per_page=50", handler.Requests[0].Uri.Query, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ARunCarriesItsJobsAndTheirSteps()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.OK, RunReply);
        handler.Reply(HttpStatusCode.OK, JobsReply);

        var run = await service.GetRunAsync("octocat", "hello-world", 9001, CancellationToken.None);

        Assert.Equal("CI", run.WorkflowName);
        Assert.Equal(2, run.Attempt);
        Assert.Equal(2, run.Jobs.Count);
        Assert.Equal("build", run.Jobs[0].Name);
        Assert.Equal(2, run.Jobs[0].Steps.Count);
        Assert.Equal("Set up job", run.Jobs[0].Steps[0].Name);
        Assert.Equal("failure", run.Jobs[0].Steps[1].Conclusion);
        Assert.Empty(run.Jobs[1].Steps);
    }

    [Theory]
    [InlineData("queued", null, "Queued")]
    [InlineData("in_progress", null, "InProgress")]
    [InlineData("completed", "success", "Success")]
    [InlineData("completed", "failure", "Failure")]
    [InlineData("completed", "cancelled", "Cancelled")]
    [InlineData("completed", "timed_out", "TimedOut")]
    [InlineData("completed", null, "Completed")]
    [InlineData("something-new", null, "Unknown")]
    public void EveryStateGitHubCanSendBecomesOneArabicPhrase(string status, string? conclusion, string expected)
    {
        var wanted = expected switch
        {
            "Queued" => Ar.Action.State.Queued,
            "InProgress" => Ar.Action.State.InProgress,
            "Success" => Ar.Action.Conclusion.Success,
            "Failure" => Ar.Action.Conclusion.Failure,
            "Cancelled" => Ar.Action.Conclusion.Cancelled,
            "TimedOut" => Ar.Action.Conclusion.TimedOut,
            "Completed" => Ar.Action.State.Completed,
            _ => Ar.Action.State.Unknown,
        };

        Assert.Equal(wanted, ActionText.State(status, conclusion));
    }

    [Fact]
    public void NoStateEverShowsTheRawTokenGitHubSent()
    {
        var phrase = ActionText.State("in_progress", null);

        Assert.DoesNotContain("in_progress", phrase, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(Ar.Action.State.InProgress, phrase);
    }

    [Fact]
    public void ARunRowCarriesItsWorkflowItsNumberItsStateItsBranchAndItsTime()
    {
        var run = new WorkflowRunSummary(
            9001,
            "CI",
            12,
            "release/1.0",
            "push",
            "completed",
            "failure",
            new DateTimeOffset(2026, 12, 22, 9, 0, 0, TimeSpan.Zero),
            "abc1234def");

        var text = ActionText.DescribeRun(run);

        Assert.Contains("CI", text, StringComparison.Ordinal);
        Assert.Contains("12", text, StringComparison.Ordinal);
        Assert.Contains(Ar.Action.Conclusion.Failure, text, StringComparison.Ordinal);
        Assert.Contains(Bidi.Isolate("release/1.0"), text, StringComparison.Ordinal);
        Assert.Contains("2026", text, StringComparison.Ordinal);
    }

    [Fact]
    public void ARunWithoutAWorkflowNameSaysUnknownRatherThanShowingNothing()
    {
        var run = new WorkflowRunSummary(1, string.Empty, 1, string.Empty, "push", "queued", null, DateTimeOffset.UnixEpoch, null);

        Assert.Contains(Ar.Common.Unknown, ActionText.DescribeRun(run), StringComparison.Ordinal);
    }

    [Fact]
    public void TheStepsOfAJobAreOneLineEachAndAnEmptyJobSaysSo()
    {
        var job = new WorkflowJob(
            1,
            "build",
            "completed",
            "success",
            null,
            null,
            new[]
            {
                new WorkflowStep(1, "Set up job", "completed", "success"),
                new WorkflowStep(2, "Run tests", "completed", "failure"),
            });

        var text = ActionText.StepsText(job);
        var lines = text.Split(Environment.NewLine);

        Assert.Equal(2, lines.Length);
        Assert.Contains("Set up job", lines[0], StringComparison.Ordinal);
        Assert.Contains(Ar.Action.Conclusion.Failure, lines[1], StringComparison.Ordinal);
        Assert.Equal(Ar.Action.Run.Steps.Empty, ActionText.StepsText(null));
    }

    [Fact]
    public void TheRunMetadataBlockCarriesEveryFactOnce()
    {
        var run = new WorkflowRunDetail(
            9001,
            "octocat/hello-world",
            "CI",
            12,
            "main",
            "push",
            "completed",
            "success",
            "abc1234def",
            2,
            new DateTimeOffset(2026, 12, 22, 9, 0, 0, TimeSpan.Zero),
            new DateTimeOffset(2026, 12, 22, 9, 5, 0, TimeSpan.Zero),
            Array.Empty<WorkflowJob>());

        var lines = ActionText.RunMetadataLines(run);

        Assert.Contains(lines, line => line.Contains(Ar.Action.Conclusion.Success, StringComparison.Ordinal));
        Assert.Contains(lines, line => line.Contains("main", StringComparison.Ordinal));
        Assert.Contains(lines, line => line.Contains("push", StringComparison.Ordinal));
        Assert.Contains(lines, line => line.Contains("abc1234def", StringComparison.Ordinal));
        Assert.Contains(lines, line => line.Contains("2", StringComparison.Ordinal));
        Assert.Contains("12", ActionText.RunNumberLine(run), StringComparison.Ordinal);
    }

    [Fact]
    public void EverySentenceTheActionScreensShowUsesLatinDigitsOnly()
    {
        var run = new WorkflowRunDetail(
            9001,
            "octocat/hello-world",
            "CI",
            1234,
            "main",
            "push",
            "completed",
            "success",
            "abc1234def",
            12,
            new DateTimeOffset(2026, 12, 22, 9, 0, 0, TimeSpan.Zero),
            null,
            Array.Empty<WorkflowJob>());

        var texts = new List<string>(ActionText.RunMetadataLines(run))
        {
            ActionText.DescribeJob(new WorkflowJob(1, "build", "completed", "success", null, null, Array.Empty<WorkflowStep>())),
            ActionText.DescribeStep(new WorkflowStep(1234, "Run tests", "completed", "failure")),
            ActionText.RunNumberLine(run),
        };

        foreach (var text in texts)
        {
            foreach (var character in text)
            {
                Assert.False(character is >= '\u0660' and <= '\u0669', "Arabic-Indic digit in: " + text);
                Assert.False(character is >= '\u06F0' and <= '\u06F9', "Arabic-Indic digit in: " + text);
            }
        }
    }

    [Fact]
    public void FocusIdsRoundTripTheRunAndTheJob()
    {
        Assert.Equal("run:9001", ActionText.FocusId(9001));
        Assert.Equal("job:2", ActionText.JobFocusId(2));
    }

    private static (GitHubActionService Service, StubHttpMessageHandler Handler) Create()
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

        return (new GitHubActionService(client), handler);
    }
}
