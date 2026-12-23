using System.Net;
using GhNvda.Contracts.Localization;
using GhNvda.Contracts.Models;
using GhNvda.Services.Api;
using GhNvda.Services.Code;
using GhNvda.Services.PullRequests;
using Xunit;

namespace GhNvda.Tests;

/// <summary>
/// The pull-request surface: what GitHub's answers turn into, whether a merge is offered at all, and the
/// two things a reader cannot check for himself, a sentence with a Latin value in the wrong order and a
/// merge that reports success without merging.
/// </summary>
public class PullRequestServiceTests
{
    private const string ListReply = """
    {"data":{"repository":{"pullRequests":{
      "totalCount":2,
      "pageInfo":{"hasNextPage":true,"endCursor":"cursor-2"},
      "nodes":[
        {"number":12,"title":"Add the diff pane","state":"OPEN","isDraft":false,"updatedAt":"2026-12-22T18:30:00Z",
         "reviewDecision":"APPROVED","author":{"login":"firas"},"comments":{"totalCount":3},
         "headRefName":"feature/diff","baseRefName":"main"},
        {"number":11,"title":"Work in progress","state":"OPEN","isDraft":true,"updatedAt":"2026-12-21T09:00:00Z",
         "reviewDecision":null,"author":{"login":"octocat"},"comments":{"totalCount":0},
         "headRefName":"wip","baseRefName":"main"}
      ]
    }}}}
    """;

    private const string DetailReply = """
    {"data":{"repository":{"viewerDefaultMergeMethod":"SQUASH","pullRequest":{
      "number":12,"title":"Add the diff pane","body":"This adds the pane.","state":"OPEN","isDraft":false,"merged":false,
      "mergeable":"MERGEABLE","mergeStateStatus":"CLEAN","reviewDecision":"APPROVED",
      "createdAt":"2026-12-20T10:00:00Z","updatedAt":"2026-12-22T18:30:00Z",
      "additions":10,"deletions":2,"changedFiles":1,
      "headRefName":"feature/diff","baseRefName":"main","headRefOid":"abc1234def",
      "author":{"login":"firas"},
      "comments":{"totalCount":1,"nodes":[{"author":{"login":"octocat"},"createdAt":"2026-12-21T08:00:00Z","body":"Looks good."}]},
      "reviews":{"totalCount":1,"nodes":[{"author":{"login":"reviewer"},"state":"APPROVED","submittedAt":"2026-12-22T09:00:00Z","body":"Approved."}]},
      "commits":{"totalCount":1,"nodes":[{"commit":{"oid":"abc1234def","messageHeadline":"Add the pane","committedDate":"2026-12-20T10:00:00Z","author":{"name":"Firas K","user":{"login":"firas"}}}}]},
      "lastCommit":{"nodes":[{"commit":{"statusCheckRollup":{"state":"SUCCESS"}}}]}
    }}}}
    """;

    private const string FilesReply = """
    [
      {"filename":"src/app.cs","status":"modified","additions":10,"deletions":2,"patch":"@@ -1,2 +1,2 @@\n--- a comment\n+++ b comment\n context"}
    ]
    """;

    [Fact]
    public async Task TheList_IsMappedWithItsReviewDecisionAndDraftState()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.OK, ListReply);

        var page = await service.GetPullRequestsAsync("octocat", "hello-world", PullRequestQuery.First, CancellationToken.None);

        Assert.Equal(2, page.Items.Count);
        Assert.Equal("cursor-2", page.NextCursor);
        Assert.Equal(12, page.Items[0].Number);
        Assert.Equal("feature/diff", page.Items[0].HeadBranch);
        Assert.Equal("main", page.Items[0].BaseBranch);
        Assert.Equal(3, page.Items[0].CommentCount);
        Assert.Equal(ReviewDecision.Approved, page.Items[0].Review);
        Assert.False(page.Items[0].IsDraft);
        Assert.True(page.Items[1].IsDraft);
        Assert.Equal(ReviewDecision.None, page.Items[1].Review);
    }

    [Fact]
    public async Task TheList_AsksForTheOpenStateOnly()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.OK, ListReply);

        await service.GetPullRequestsAsync("octocat", "hello-world", PullRequestQuery.First, CancellationToken.None);

        var body = handler.Requests[0].Body ?? string.Empty;
        Assert.Contains("\"states\":[\"OPEN\"]", body, StringComparison.Ordinal);
        Assert.Contains("\"owner\":\"octocat\"", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheDetail_CarriesTheDescriptionTheConversationTheCommitsAndTheFiles()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.OK, DetailReply);
        handler.Reply(HttpStatusCode.OK, FilesReply);

        var detail = await service.GetPullRequestAsync("octocat", "hello-world", 12, CancellationToken.None);

        Assert.NotNull(detail);
        Assert.Equal("This adds the pane.", detail!.Body);
        Assert.Equal("feature/diff", detail.HeadBranch);
        Assert.Equal("main", detail.BaseBranch);
        Assert.Single(detail.Comments);
        Assert.Equal("Looks good.", detail.Comments[0].Body);
        Assert.Single(detail.Reviews);
        Assert.Equal(PullRequestReviewState.Approved, detail.Reviews[0].State);
        Assert.Single(detail.Commits);
        Assert.Equal("Add the pane", detail.Commits[0].Title);
        Assert.Single(detail.Files);
        Assert.Equal(CommitFileStatus.Modified, detail.Files[0].Status);
        Assert.Contains("@@ -1,2 +1,2 @@", detail.Files[0].Patch ?? string.Empty, StringComparison.Ordinal);
        Assert.Equal(PullRequestChecks.Success, detail.Checks);
        Assert.Equal(PullRequestMergeState.Clean, detail.MergeState);
        Assert.Equal(PullRequestMergeable.Mergeable, detail.Mergeable);
        Assert.Equal(PullRequestMergeMethod.Squash, detail.DefaultMergeMethod);
    }

    [Fact]
    public async Task TheFilesAreReadFromTheRestEndpointThatCarriesThePatch()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.OK, DetailReply);
        handler.Reply(HttpStatusCode.OK, FilesReply);

        await service.GetPullRequestAsync("octocat", "hello-world", 12, CancellationToken.None);

        var filesRequest = handler.Requests[1];
        Assert.Equal(HttpMethod.Get, filesRequest.Method);
        Assert.Contains("/repos/octocat/hello-world/pulls/12/files", filesRequest.Uri.AbsolutePath, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AConflictIsReportedAndTheMergeIsNotOffered()
    {
        var detail = Detail(mergeable: PullRequestMergeable.Conflicting, mergeState: PullRequestMergeState.Dirty);

        var plan = MergePlanner.PlanFor(detail);

        Assert.False(plan.CanMerge);
        Assert.Contains(MergeBlocker.Conflicts, plan.Blockers);
    }

    [Fact]
    public void ABranchThatIsBehindIsReportedAndTheMergeIsNotOffered()
    {
        var plan = MergePlanner.PlanFor(Detail(mergeable: PullRequestMergeable.Mergeable, mergeState: PullRequestMergeState.Behind));

        Assert.False(plan.CanMerge);
        Assert.Contains(MergeBlocker.Behind, plan.Blockers);
    }

    [Fact]
    public void AFailedCheckIsReportedAndTheMergeIsNotOffered()
    {
        var plan = MergePlanner.PlanFor(Detail(checks: PullRequestChecks.Failure));

        Assert.False(plan.CanMerge);
        Assert.Contains(MergeBlocker.ChecksFailed, plan.Blockers);
    }

    [Fact]
    public void ARequestForChangesIsReportedAndTheMergeIsNotOffered()
    {
        var plan = MergePlanner.PlanFor(Detail(review: ReviewDecision.ChangesRequested));

        Assert.False(plan.CanMerge);
        Assert.Contains(MergeBlocker.ChangesRequested, plan.Blockers);
    }

    [Fact]
    public void ADraftIsReportedAndTheMergeIsNotOffered()
    {
        var plan = MergePlanner.PlanFor(Detail(draft: true));

        Assert.False(plan.CanMerge);
        Assert.Contains(MergeBlocker.Draft, plan.Blockers);
    }

    [Fact]
    public void ACleanPullRequestIsTheOnlyOneThatIsOffered()
    {
        var plan = MergePlanner.PlanFor(Detail());

        Assert.True(plan.CanMerge);
        Assert.Empty(plan.Blockers);
        Assert.Equal("feature/diff", plan.HeadBranch);
        Assert.Equal("main", plan.BaseBranch);
        Assert.Equal(PullRequestMergeMethod.Squash, plan.Method);
    }

    [Fact]
    public void EveryBlockerHasItsOwnArabicSentenceAndThePlanLinesNameBothBranches()
    {
        var sentences = new HashSet<string>(StringComparer.Ordinal);

        foreach (var blocker in Enum.GetValues<MergeBlocker>())
        {
            var line = PullRequestText.BlockerLine(blocker);

            Assert.False(string.IsNullOrWhiteSpace(line));
            Assert.True(sentences.Add(line), "two blockers share one sentence: " + blocker);
        }

        var plan = MergePlanner.PlanFor(Detail());
        var lines = PullRequestText.MergePlanLines(plan);

        Assert.Equal(3, lines.Count);
        Assert.Contains(Bidi.LeftToRightIsolate.ToString(), lines[0], StringComparison.Ordinal);
        Assert.Contains("feature/diff", Bidi.Strip(lines[0]), StringComparison.Ordinal);
        Assert.Contains("main", Bidi.Strip(lines[0]), StringComparison.Ordinal);
    }

    [Fact]
    public async Task AMergeThatDidNotHappenIsNeverReportedAsASuccess()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.OK, "{\"merged\":false,\"message\":\"Pull Request is not mergeable\"}");

        var failure = await Assert.ThrowsAsync<GitHubException>(
            () => service.MergeAsync("octocat", "hello-world", 12, PullRequestMergeMethod.Merge, CancellationToken.None));

        Assert.Equal(GitHubErrorKind.Validation, failure.Error.Kind);
    }

    [Fact]
    public async Task AMergeThatHappenedReportsTheCommitItCreated()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.OK, "{\"merged\":true,\"sha\":\"deadbeef\"}");

        var result = await service.MergeAsync("octocat", "hello-world", 12, PullRequestMergeMethod.Squash, CancellationToken.None);

        Assert.True(result.Merged);
        Assert.Equal("deadbeef", result.MergeSha);
        Assert.Contains("\"merge_method\":\"squash\"", handler.Requests[0].Body ?? string.Empty, StringComparison.Ordinal);
        Assert.Equal(HttpMethod.Put, handler.Requests[0].Method);
    }

    [Fact]
    public async Task AReviewIsSentWithTheVerdictGitHubExpects()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.OK, "{\"state\":\"CHANGES_REQUESTED\",\"user\":{\"login\":\"firas\"}}");

        var result = await service.SubmitReviewAsync(
            "octocat",
            "hello-world",
            12,
            PullRequestReviewVerdict.RequestChanges,
            "Please split this function.",
            CancellationToken.None);

        Assert.Equal(PullRequestReviewState.ChangesRequested, result.State);
        Assert.Equal("firas", result.AuthorLogin);
        Assert.Contains("\"event\":\"REQUEST_CHANGES\"", handler.Requests[0].Body ?? string.Empty, StringComparison.Ordinal);
        Assert.Equal(HttpMethod.Post, handler.Requests[0].Method);
    }

    [Fact]
    public async Task ACommentWithNoTextIsRefusedBeforeItIsSent()
    {
        var (service, handler) = Create();

        await Assert.ThrowsAsync<GitHubException>(
            () => service.SubmitReviewAsync(
                "octocat",
                "hello-world",
                12,
                PullRequestReviewVerdict.Comment,
                "   ",
                CancellationToken.None));

        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task AnApprovalMayCarryNoText()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.OK, "{\"state\":\"APPROVED\",\"user\":{\"login\":\"firas\"}}");

        var result = await service.SubmitReviewAsync(
            "octocat",
            "hello-world",
            12,
            PullRequestReviewVerdict.Approve,
            string.Empty,
            CancellationToken.None);

        Assert.Equal(PullRequestReviewState.Approved, result.State);
        Assert.Single(handler.Requests);
    }

    [Fact]
    public void ARowCarriesItsNumberItsAuthorAndItsReviewDecisionInArabic()
    {
        var summary = new PullRequestSummary(
            12,
            "Add the diff pane",
            PullRequestState.Open,
            false,
            "firas",
            new DateTimeOffset(2026, 12, 22, 18, 30, 0, TimeSpan.Zero),
            3,
            "feature/diff",
            "main",
            ReviewDecision.Approved);

        var text = PullRequestText.DescribeRow(summary);
        var plain = Bidi.Strip(text);

        Assert.Contains("12", plain, StringComparison.Ordinal);
        Assert.Contains("Add the diff pane", plain, StringComparison.Ordinal);
        Assert.Contains("firas", plain, StringComparison.Ordinal);
        Assert.Contains(PullRequestText.ReviewName(ReviewDecision.Approved), plain, StringComparison.Ordinal);
        Assert.True(Bidi.HasControls(text));
    }

    [Fact]
    public void ADraftReadsAsADraftAndAMergedRequestReadsAsMerged()
    {
        Assert.Equal(Ar.Pr.State.Draft, PullRequestText.State(PullRequestState.Open, true));
        Assert.Equal(Ar.Pr.State.Merged, PullRequestText.State(PullRequestState.Merged, false));
        Assert.Equal(Ar.Pr.State.Closed, PullRequestText.State(PullRequestState.Closed, false));
        Assert.Equal(Ar.Pr.State.Open, PullRequestText.State(PullRequestState.Open, false));
    }

    private static PullRequestDetail Detail(
        bool draft = false,
        PullRequestMergeable mergeable = PullRequestMergeable.Mergeable,
        PullRequestMergeState mergeState = PullRequestMergeState.Clean,
        PullRequestChecks checks = PullRequestChecks.Success,
        ReviewDecision review = ReviewDecision.Approved)
    {
        var when = new DateTimeOffset(2026, 12, 22, 18, 30, 0, TimeSpan.Zero);

        return new PullRequestDetail(
            "octocat/hello-world",
            12,
            "Add the diff pane",
            "This adds the pane.",
            PullRequestState.Open,
            draft,
            "firas",
            when,
            when,
            "feature/diff",
            "main",
            "abc1234def",
            10,
            2,
            1,
            review,
            mergeable,
            mergeState,
            checks,
            PullRequestMergeMethod.Squash,
            Array.Empty<PullRequestComment>(),
            Array.Empty<PullRequestReview>(),
            Array.Empty<PullRequestCommit>(),
            Array.Empty<ChangedFile>());
    }

    private static (GitHubPullRequestService Service, StubHttpMessageHandler Handler) Create()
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

        return (new GitHubPullRequestService(client), handler);
    }
}
