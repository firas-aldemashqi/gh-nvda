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
        Assert.Equal("artifact:8001", ActionText.ArtifactFocusId(8001));
    }

    // ---------------------------------------------------------------- the artifacts

    private const string ArtifactsReply = """
    {"total_count":2,"artifacts":[
      {"id":8001,"name":"screenshots","size_in_bytes":3145728,"expired":false,"created_at":"2026-12-22T09:00:00Z","expires_at":"2027-01-15T09:00:00Z","archive_download_url":"https://api.github.com/repos/octocat/hello-world/actions/artifacts/8001/zip"},
      {"id":7990,"name":"logs-archive","size_in_bytes":655360,"expired":true,"created_at":"2026-11-01T09:00:00Z","expires_at":"2026-11-30T09:00:00Z","archive_download_url":"https://api.github.com/repos/octocat/hello-world/actions/artifacts/7990/zip"}
    ]}
    """;

    [Fact]
    public async Task TheArtifactsOfARun_AreMappedFieldByField()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.OK, ArtifactsReply);

        var page = await service.GetArtifactsAsync("octocat", "hello-world", 9001, new PagedRequest(2), CancellationToken.None);

        Assert.Equal(2, page.Items.Count);
        Assert.Equal(2, page.TotalCount);

        var first = page.Items[0];
        Assert.Equal(8001, first.Id);
        Assert.Equal("screenshots", first.Name);
        Assert.Equal(3145728, first.SizeInBytes);
        Assert.False(first.Expired);
        Assert.Equal(DateTimeOffset.Parse("2027-01-15T09:00:00Z"), first.ExpiresAt);
        Assert.EndsWith("/actions/artifacts/8001/zip", first.ArchiveDownloadUrl, StringComparison.Ordinal);

        Assert.True(page.Items[1].Expired);
    }

    [Fact]
    public async Task TheArtifactsAreAskedForByPageUnderTheRun()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.OK, ArtifactsReply);

        await service.GetArtifactsAsync("octocat", "hello-world", 9001, new PagedRequest(50, "2"), CancellationToken.None);

        Assert.EndsWith("/repos/octocat/hello-world/actions/runs/9001/artifacts", handler.Requests[0].Uri.AbsolutePath, StringComparison.Ordinal);
        Assert.Contains("page=2", handler.Requests[0].Uri.Query, StringComparison.Ordinal);
        Assert.Contains("per_page=50", handler.Requests[0].Uri.Query, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheLastArtifactPage_OffersNoNextPage()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.OK, """
        {"total_count":1,"artifacts":[
          {"id":8001,"name":"screenshots","size_in_bytes":10,"expired":false}
        ]}
        """);

        var page = await service.GetArtifactsAsync("octocat", "hello-world", 9001, PagedRequest.First, CancellationToken.None);

        Assert.Null(page.NextCursor);
    }

    // ------------------------------------------------------------------ the writes

    [Fact]
    public async Task ReRunningAWholeRunPostsToItsOwnAddress()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.Created, "{}");

        await service.ReRunAsync("octocat", "hello-world", 9001, CancellationToken.None);

        Assert.Equal(HttpMethod.Post, handler.Requests[0].Method);
        Assert.EndsWith("/repos/octocat/hello-world/actions/runs/9001/rerun", handler.Requests[0].Uri.AbsolutePath, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReRunningFailedJobsPostsToItsOwnAddress()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.Created, "{}");

        await service.ReRunFailedJobsAsync("octocat", "hello-world", 9001, CancellationToken.None);

        Assert.Equal(HttpMethod.Post, handler.Requests[0].Method);
        Assert.EndsWith("/repos/octocat/hello-world/actions/runs/9001/rerun-failed-jobs", handler.Requests[0].Uri.AbsolutePath, StringComparison.Ordinal);
    }

    [Fact]
    public async Task CancellingARunPostsToItsOwnAddress()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.Accepted, "{}");

        await service.CancelRunAsync("octocat", "hello-world", 9001, CancellationToken.None);

        Assert.Equal(HttpMethod.Post, handler.Requests[0].Method);
        Assert.EndsWith("/repos/octocat/hello-world/actions/runs/9001/cancel", handler.Requests[0].Uri.AbsolutePath, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ACancelGitHubRefusesKeepsItsConflictStatus()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.Conflict, """{"message":"Cannot cancel a completed run"}""");

        var failure = await Assert.ThrowsAsync<GitHubException>(
            () => service.CancelRunAsync("octocat", "hello-world", 9001, CancellationToken.None));

        Assert.Equal(409, failure.Error.StatusCode);
    }

    // ------------------------------------------------------------- what may be done

    [Fact]
    public void AFinishedSuccessfulRunCanBeRunAgainButNothingFailed()
    {
        var plan = RunActionPlanner.Plan(Run("completed", "success", Job("build", "completed", "success")));

        Assert.True(plan.CanReRun);
        Assert.False(plan.CanReRunFailed);
        Assert.False(plan.CanCancel);
        Assert.Contains(RunActionBlocker.AlreadyFinished, plan.Blockers);
        Assert.Contains(RunActionBlocker.NothingFailed, plan.Blockers);
    }

    [Fact]
    public void ARunningRunCanBeCancelledAndNotRunAgain()
    {
        var plan = RunActionPlanner.Plan(Run("in_progress", null, Job("build", "in_progress", null)));

        Assert.False(plan.CanReRun);
        Assert.False(plan.CanReRunFailed);
        Assert.True(plan.CanCancel);
        Assert.Contains(RunActionBlocker.StillRunning, plan.Blockers);
        Assert.DoesNotContain(RunActionBlocker.AlreadyFinished, plan.Blockers);
    }

    [Fact]
    public void AFinishedFailedRunOffersBothReRuns()
    {
        var plan = RunActionPlanner.Plan(Run("completed", "failure", Job("build", "completed", "failure")));

        Assert.True(plan.CanReRun);
        Assert.True(plan.CanReRunFailed);
        Assert.False(plan.CanCancel);
        Assert.DoesNotContain(RunActionBlocker.NothingFailed, plan.Blockers);
    }

    [Fact]
    public void ASkippedJobIsNotSomethingToRunAgain()
    {
        var plan = RunActionPlanner.Plan(Run("completed", "success", Job("deploy", "completed", "skipped")));

        Assert.False(plan.CanReRunFailed);
        Assert.Contains(RunActionBlocker.NothingFailed, plan.Blockers);
    }

    [Fact]
    public void EveryPlanLineIsArabicAndSaysWhatMayBeDone()
    {
        var plan = RunActionPlanner.Plan(Run("completed", "failure", Job("build", "completed", "failure")));
        var lines = ActionText.ActionStateLines(plan);

        Assert.Contains(Ar.Action.Command.CanReRun, lines);
        Assert.Contains(Ar.Action.Command.CanReRunFailed, lines);
        Assert.Contains(Ar.Action.Blocker.AlreadyFinished, lines);
        Assert.DoesNotContain(Ar.Action.Command.CanCancel, lines);
    }

    [Fact]
    public void EveryQuestionBeforeAnActionNamesTheRun()
    {
        var run = Run("completed", "failure", Job("build", "completed", "failure"));

        foreach (var question in new[]
        {
            ActionText.ReRunQuestion(run),
            ActionText.ReRunFailedQuestion(run),
            ActionText.CancelQuestion(run),
        })
        {
            Assert.Contains("12", question, StringComparison.Ordinal);
            Assert.Contains(Bidi.Isolate("CI"), question, StringComparison.Ordinal);
        }
    }

    // ------------------------------------------------------------------- the log

    [Fact]
    public void EveryLineOfALogKeepsItsOwnOrder()
    {
        var log = ActionText.LogText("Build started" + Environment.NewLine + "Build finished", truncated: false);
        var lines = log.Split(Environment.NewLine);

        Assert.Equal(2, lines.Length);
        Assert.Equal(Bidi.Isolate("Build started"), lines[0]);
        Assert.Equal(Bidi.Isolate("Build finished"), lines[1]);
        Assert.DoesNotContain(Ar.Action.Log.Truncated, log, StringComparison.Ordinal);
    }

    [Fact]
    public void ACutLogSaysSoInArabicAtItsEnd()
    {
        var log = ActionText.LogText("Build started", truncated: true);
        var lines = log.Split(Environment.NewLine);

        Assert.Equal(2, lines.Length);
        Assert.Equal(Ar.Action.Log.Truncated, lines[1]);
    }

    [Fact]
    public void ALineThatAlreadyCarriesItsOwnDirectionIsLeftAlone()
    {
        var isolated = Bidi.Isolate("already isolated");
        var log = ActionText.LogText(isolated, truncated: false);

        Assert.Equal(isolated, log);
    }

    // -------------------------------------------------------------- the artifact row

    [Fact]
    public void AnArtifactRowCarriesItsNameItsSizeAndWhenItExpires()
    {
        var artifact = new WorkflowArtifact(
            8001,
            "screenshots",
            3145728,
            false,
            new DateTimeOffset(2026, 12, 22, 9, 0, 0, TimeSpan.Zero),
            new DateTimeOffset(2027, 1, 15, 9, 0, 0, TimeSpan.Zero),
            null);

        var text = ActionText.DescribeArtifact(artifact);

        Assert.Contains(Bidi.Isolate("screenshots"), text, StringComparison.Ordinal);
        Assert.Contains("2027", text, StringComparison.Ordinal);
        Assert.DoesNotContain(Ar.Action.Artifact.A11yExpired, text, StringComparison.Ordinal);
    }

    [Fact]
    public void AnExpiredArtifactSaysItCannotBeDownloaded()
    {
        var artifact = new WorkflowArtifact(7990, "logs-archive", 1024, true, null, null, null);

        var text = ActionText.DescribeArtifact(artifact);

        // The tail of the expired sentence is the part that says it cannot be downloaded; it is taken
        // from the catalog instead of being retyped here.
        var tail = Ar.Action.Artifact.A11yExpired.Split("{1}")[1].Trim();

        Assert.Contains(tail, text, StringComparison.Ordinal);
        Assert.DoesNotContain("2027", text, StringComparison.Ordinal);
    }

    [Fact]
    public void EverySentenceTheNewActionScreensShowUsesLatinDigitsOnly()
    {
        var run = Run("completed", "failure", Job("build", "completed", "failure"));
        var artifact = new WorkflowArtifact(
            8001,
            "screenshots",
            3145728,
            false,
            new DateTimeOffset(2026, 12, 22, 9, 0, 0, TimeSpan.Zero),
            new DateTimeOffset(2027, 1, 15, 9, 0, 0, TimeSpan.Zero),
            null);

        var texts = new List<string>(ActionText.ActionStateLines(RunActionPlanner.Plan(run)))
        {
            ActionText.DescribeArtifact(artifact),
            ActionText.ArtifactCount(1234),
            ActionText.ReRunQuestion(run),
            ActionText.ReRunFailedQuestion(run),
            ActionText.CancelQuestion(run),
            ActionText.ReRunRequested(run.RunNumber),
            ActionText.ReRunFailedRequested(run.RunNumber),
            ActionText.CancelRequested(run.RunNumber),
            ActionText.LogScopeStep(new WorkflowStep(1234, "Run tests", "completed", "failure")),
            ActionText.ArtifactDownloadProgress(1024, 4096, 25),
            ActionText.ArtifactDownloadFinished("screenshots", "/tmp/screenshots.zip"),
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

    private static WorkflowRunDetail Run(string status, string? conclusion, params WorkflowJob[] jobs) =>
        new(
            9001,
            "octocat/hello-world",
            "CI",
            12,
            "main",
            "push",
            status,
            conclusion,
            "abc1234def",
            1,
            new DateTimeOffset(2026, 12, 22, 9, 0, 0, TimeSpan.Zero),
            null,
            jobs);

    private static WorkflowJob Job(string name, string status, string? conclusion) =>
        new(1, name, status, conclusion, null, null, Array.Empty<WorkflowStep>());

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
