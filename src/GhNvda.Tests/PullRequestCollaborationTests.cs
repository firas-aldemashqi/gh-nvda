using System.Net;
using GhNvda.Contracts.Localization;
using GhNvda.Contracts.Models;
using GhNvda.Services.Api;
using GhNvda.Services.PullRequests;
using Xunit;

namespace GhNvda.Tests;

/// <summary>
/// The second half of the pull-request surface: the branches a pull request is opened from and into, one
/// comment on one line of the diff, the review conversations and their resolved state, asking for a
/// review, and the reasons GitHub refuses a merge.
///
/// Two things are held here that a reader cannot check for himself: that a suggestion is one comment with
/// GitHub's own fence in its body rather than a second endpoint, and that a refusal's English message
/// never becomes the Arabic sentence on the screen.
/// </summary>
public class PullRequestCollaborationTests
{
    private const string BranchesReply = """
    {"data":{"repository":{"defaultBranchRef":{"name":"main"},"refs":{"totalCount":2,"nodes":[
      {"name":"feature/diff","target":{"oid":"bbb222"}},
      {"name":"main","target":{"oid":"aaa111"}}
    ]}}}}
    """;

    private const string LineCommentReply = """
    {"id":987,"path":"src/app.cs","line":12,"side":"RIGHT","body":"Why this way?",
     "created_at":"2026-12-22T09:00:00Z",
     "html_url":"https://github.com/octocat/hello-world/pull/12#discussion_r987",
     "user":{"login":"firas"}}
    """;

    [Fact]
    public async Task TheBranchesCarryTheDefaultOneAndOpenOnItAsTheBase()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.OK, BranchesReply);

        var branches = await service.GetBranchesAsync("octocat", "hello-world", CancellationToken.None);

        Assert.Equal(2, branches.Branches.Count);
        Assert.Equal("main", branches.DefaultBranch);
        Assert.True(branches.Branches.Single(branch => branch.Name == "main").IsDefault);
        Assert.False(branches.Branches.Single(branch => branch.Name == "feature/diff").IsDefault);
        Assert.Equal("aaa111", branches.Branches.Single(branch => branch.Name == "main").Sha);

        // The base is the default branch and the head is the other one, so the form never opens on a pull
        // request from a branch into itself.
        Assert.Equal("main", branches.BaseSelection);
        Assert.Equal("feature/diff", branches.HeadSelection);
    }

    [Fact]
    public async Task ALineCommentGoesToThePathTheLineAndTheSideThatWereChosen()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.OK, LineCommentReply);

        var comment = await service.AddLineCommentAsync(
            "octocat",
            "hello-world",
            12,
            new PullRequestLineCommentDraft("src/app.cs", 12, PullRequestDiffSide.Left, "abc1234def", "Why this way?"),
            CancellationToken.None);

        Assert.Equal(987, comment.Id);
        Assert.Equal("src/app.cs", comment.Path);
        Assert.Equal(12, comment.Line);
        Assert.Equal(PullRequestDiffSide.Right, comment.Side);
        Assert.Equal("firas", comment.AuthorLogin);

        var body = handler.Requests[0].Body ?? string.Empty;
        Assert.Contains("\"path\":\"src/app.cs\"", body, StringComparison.Ordinal);
        Assert.Contains("\"line\":12", body, StringComparison.Ordinal);
        Assert.Contains("\"side\":\"LEFT\"", body, StringComparison.Ordinal);
        Assert.Contains("\"commit_id\":\"abc1234def\"", body, StringComparison.Ordinal);
        Assert.Equal(HttpMethod.Post, handler.Requests[0].Method);
        Assert.EndsWith("/pulls/12/comments", handler.Requests[0].Uri.AbsolutePath, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ALineCommentWithNoBodyIsRefusedBeforeItIsSent()
    {
        var (service, handler) = Create();

        await Assert.ThrowsAsync<GitHubException>(() => service.AddLineCommentAsync(
            "octocat",
            "hello-world",
            12,
            new PullRequestLineCommentDraft("src/app.cs", 12, PullRequestDiffSide.Right, "abc1234def", "   "),
            CancellationToken.None));

        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task ALineCommentGitHubDidNotReturnIsAFailureAndNotASuccess()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.Created, string.Empty);

        var failure = await Assert.ThrowsAsync<GitHubException>(() => service.AddLineCommentAsync(
            "octocat",
            "hello-world",
            12,
            new PullRequestLineCommentDraft("src/app.cs", 12, PullRequestDiffSide.Right, "abc1234def", "Why this way?"),
            CancellationToken.None));

        Assert.Equal(GitHubErrorKind.Validation, failure.Error.Kind);
    }

    [Fact]
    public void ASuggestionIsOneCommentWhoseBodyCarriesGitHubsOwnFence()
    {
        var body = PullRequestText.SuggestionBody("    var total = 0;");

        Assert.StartsWith("```suggestion", body, StringComparison.Ordinal);
        Assert.EndsWith("```", body, StringComparison.Ordinal);
        Assert.Contains("    var total = 0;", body, StringComparison.Ordinal);

        // A suggestion is only offered on the new side: GitHub refuses one on a removed line.
        Assert.True(PullRequestText.CanSuggest(new GhNvda.Contracts.Formatting.DiffLine(null, 12, GhNvda.Contracts.Formatting.DiffLineKind.Added, "x")));
        Assert.True(PullRequestText.CanSuggest(new GhNvda.Contracts.Formatting.DiffLine(11, 12, GhNvda.Contracts.Formatting.DiffLineKind.Context, "x")));
        Assert.False(PullRequestText.CanSuggest(new GhNvda.Contracts.Formatting.DiffLine(12, null, GhNvda.Contracts.Formatting.DiffLineKind.Removed, "x")));
    }

    [Fact]
    public async Task ResolvingAThreadSendsTheMutationAndTheAnswerDecidesTheRow()
    {
        var (service, handler) = Create();

        // GitHub answers with the thread still open: the request asked to resolve it, the answer wins.
        handler.Reply(HttpStatusCode.OK, "{\"data\":{\"resolveReviewThread\":{\"thread\":{\"id\":\"T1\",\"isResolved\":false}}}}");

        var state = await service.SetThreadResolvedAsync("octocat", "hello-world", 12, "T1", true, CancellationToken.None);

        Assert.Equal("T1", state.Id);
        Assert.False(state.IsResolved);
        Assert.Contains("resolveReviewThread", handler.Requests[0].Body ?? string.Empty, StringComparison.Ordinal);
        Assert.Contains("\"threadId\":\"T1\"", handler.Requests[0].Body ?? string.Empty, StringComparison.Ordinal);
    }

    [Fact]
    public async Task UnresolvingAThreadSendsTheOtherMutation()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.OK, "{\"data\":{\"unresolveReviewThread\":{\"thread\":{\"id\":\"T1\",\"isResolved\":false}}}}");

        var state = await service.SetThreadResolvedAsync("octocat", "hello-world", 12, "T1", false, CancellationToken.None);

        Assert.False(state.IsResolved);
        Assert.Contains("unresolveReviewThread", handler.Requests[0].Body ?? string.Empty, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AThreadMutationWithoutAThreadIsAFailure()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.OK, "{\"data\":{\"resolveReviewThread\":{\"thread\":null}}}");

        await Assert.ThrowsAsync<GitHubException>(() =>
            service.SetThreadResolvedAsync("octocat", "hello-world", 12, "T1", true, CancellationToken.None));
    }

    [Fact]
    public async Task TheReviewerCandidatesAreTheCollaboratorsAndTheTeams()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.OK, "[{\"login\":\"salma\"},{\"login\":\"omar\"}]");
        handler.Reply(HttpStatusCode.OK, "[{\"name\":\"Core\",\"slug\":\"core\"}]");

        var candidates = await service.GetReviewerCandidatesAsync("octocat", "hello-world", CancellationToken.None);

        Assert.Equal(new[] { "salma", "omar" }, candidates.Users);
        Assert.Equal(new[] { "core" }, candidates.Teams);
        Assert.False(candidates.IsEmpty);
    }

    [Fact]
    public async Task ARepositoryWithoutTeamsStillOffersItsCollaborators()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.OK, "[{\"login\":\"salma\"}]");
        handler.Reply(HttpStatusCode.NotFound, "{\"message\":\"Not Found\"}");

        var candidates = await service.GetReviewerCandidatesAsync("octocat", "hello-world", CancellationToken.None);

        Assert.Equal(new[] { "salma" }, candidates.Users);
        Assert.Empty(candidates.Teams);
    }

    [Fact]
    public async Task AReviewRequestCarriesLoginsAndTeamSlugs()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.Created, """
        {"requested_reviewers":[{"login":"salma"}],"requested_teams":[{"name":"Core","slug":"core"}]}
        """);

        var accepted = await service.RequestReviewersAsync(
            "octocat",
            "hello-world",
            12,
            new[] { "salma" },
            new[] { "core" },
            CancellationToken.None);

        Assert.Equal(2, accepted.Count);
        Assert.Contains(accepted, reviewer => !reviewer.IsTeam && reviewer.Name == "salma");
        Assert.Contains(accepted, reviewer => reviewer.IsTeam && reviewer.Name == "core");

        var body = handler.Requests[0].Body ?? string.Empty;
        Assert.Contains("\"reviewers\":[\"salma\"]", body, StringComparison.Ordinal);
        Assert.Contains("\"team_reviewers\":[\"core\"]", body, StringComparison.Ordinal);
        Assert.EndsWith("/pulls/12/requested_reviewers", handler.Requests[0].Uri.AbsolutePath, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AReviewRequestWithNobodyIsRefusedBeforeItIsSent()
    {
        var (service, handler) = Create();

        await Assert.ThrowsAsync<GitHubException>(() => service.RequestReviewersAsync(
            "octocat",
            "hello-world",
            12,
            Array.Empty<string>(),
            Array.Empty<string>(),
            CancellationToken.None));

        Assert.Empty(handler.Requests);
    }

    [Theory]
    [InlineData("Pull request is not mergeable", MergeRefusal.NotMergeable)]
    [InlineData("Pull request is not mergeable: the base branch policy prohibits the merge.", MergeRefusal.Protected)]
    [InlineData("Required status check \"ci\" is expected.", MergeRefusal.ChecksRequired)]
    [InlineData("At least 1 approving review is required by reviewers with write access.", MergeRefusal.ReviewRequired)]
    [InlineData("Conversation must be resolved before merging.", MergeRefusal.ConversationNotResolved)]
    [InlineData("The head branch was modified. Review and try the merge again.", MergeRefusal.HeadChanged)]
    [InlineData("Merge commits are not allowed on this repository.", MergeRefusal.MethodNotAllowed)]
    [InlineData("Pull request is already merged", MergeRefusal.AlreadyMerged)]
    [InlineData("Something nobody has seen before", MergeRefusal.Unknown)]
    public void EveryRefusalGitHubWordsIsReadAsOneOfTheReasons(string message, MergeRefusal expected) =>
        Assert.Equal(expected, MergeRefusals.Classify(message));

    [Fact]
    public void ARefusalNeverPrintsGitHubsEnglishMessage()
    {
        var error = new GitHubError(
            GitHubErrorKind.Unknown,
            PullRequestOperations.Merge,
            405,
            "req-1",
            "Pull request is not mergeable: the base branch policy prohibits the merge.");

        var sentence = PullRequestText.MergeRefused(error);

        Assert.DoesNotContain("mergeable", sentence, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("policy", sentence, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(PullRequestText.RefusalLine(MergeRefusal.Protected), sentence, StringComparison.Ordinal);
    }

    [Fact]
    public void EveryRefusalHasItsOwnArabicSentence()
    {
        var sentences = Enum.GetValues<MergeRefusal>()
            .Select(PullRequestText.RefusalLine)
            .ToList();

        Assert.Equal(sentences.Count, sentences.Distinct(StringComparer.Ordinal).Count());

        foreach (var sentence in sentences)
        {
            Assert.False(string.IsNullOrWhiteSpace(sentence));
            Assert.DoesNotContain("GitHub's", sentence, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void TheChosenMethodChangesThePlanAndNotTheReasons()
    {
        var detail = Detail();

        var byDefault = MergePlanner.PlanFor(detail);
        var byRebase = MergePlanner.PlanFor(detail, PullRequestMergeMethod.Rebase);

        Assert.Equal(PullRequestMergeMethod.Squash, byDefault.Method);
        Assert.Equal(PullRequestMergeMethod.Rebase, byRebase.Method);
        Assert.Equal(byDefault.Blockers, byRebase.Blockers);
        Assert.Equal(byDefault.CanMerge, byRebase.CanMerge);
    }

    [Fact]
    public void AThreadRowSaysWhetherItIsResolved()
    {
        var open = Thread(resolved: false, outdated: false);
        var resolved = Thread(resolved: true, outdated: false);
        var outdated = Thread(resolved: false, outdated: true);

        Assert.Contains(Ar.Pr.Threads.State.Open, PullRequestText.DescribeThread(0, open), StringComparison.Ordinal);
        Assert.Contains(Ar.Pr.Threads.State.Resolved, PullRequestText.DescribeThread(0, resolved), StringComparison.Ordinal);
        Assert.Contains(Ar.Pr.Threads.State.Outdated, PullRequestText.DescribeThread(0, outdated), StringComparison.Ordinal);

        Assert.Equal(Ar.Pr.Threads.Resolve, PullRequestText.ResolveAction(open));
        Assert.Equal(Ar.Pr.Threads.Unresolve, PullRequestText.ResolveAction(resolved));
    }

    [Fact]
    public void AThreadBodyCarriesEveryCommentWithWhoWroteIt()
    {
        var body = PullRequestText.ThreadBody(Thread(resolved: false, outdated: false));

        Assert.Contains("salma", body, StringComparison.Ordinal);
        Assert.Contains("Explain the shortcut in the docs.", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheDetailCarriesItsConversationsAndItsRequestedReviewers()
    {
        var (service, handler) = Create();
        handler.Reply(HttpStatusCode.OK, DetailReply);
        handler.Reply(HttpStatusCode.OK, "[]");

        var detail = await service.GetPullRequestAsync("octocat", "hello-world", 12, CancellationToken.None);

        Assert.NotNull(detail);
        Assert.Single(detail!.Threads);
        Assert.False(detail.Threads[0].IsResolved);
        Assert.Equal("src/app.cs", detail.Threads[0].Path);
        Assert.Equal(12, detail.Threads[0].Line);
        Assert.Single(detail.Threads[0].Comments);
        Assert.Equal("salma", detail.Threads[0].Comments[0].AuthorLogin);

        Assert.Equal(2, detail.RequestedReviewers.Count);
        Assert.Contains(detail.RequestedReviewers, reviewer => !reviewer.IsTeam && reviewer.Name == "omar");
        Assert.Contains(detail.RequestedReviewers, reviewer => reviewer.IsTeam && reviewer.Name == "core");
    }

    [Fact]
    public async Task TheSamplePullRequestCarriesItsConversationsAndItsReviewers()
    {
        var service = new GhNvda.Services.Sample.SamplePullRequests();

        var detail = await service.GetPullRequestAsync("firas", "qalam", 34, CancellationToken.None);

        Assert.NotNull(detail);
        Assert.NotEmpty(detail!.Threads);
        Assert.NotEmpty(detail.RequestedReviewers);

        var branches = await service.GetBranchesAsync("firas", "qalam", CancellationToken.None);

        Assert.False(branches.IsEmpty);
        Assert.Equal("main", branches.BaseSelection);

        // The sample form must open on two different branches, or the demo shows a refusal before it shows
        // the form.
        Assert.NotEqual(branches.BaseSelection, branches.HeadSelection);
    }

    private const string DetailReply = """
    {"data":{"repository":{"viewerDefaultMergeMethod":"SQUASH","pullRequest":{
      "number":12,"title":"Add the pane","body":"","state":"OPEN","isDraft":false,"merged":false,
      "mergeable":"MERGEABLE","mergeStateStatus":"CLEAN","reviewDecision":"APPROVED",
      "createdAt":"2026-12-20T10:00:00Z","updatedAt":"2026-12-22T18:30:00Z",
      "additions":1,"deletions":0,"changedFiles":1,
      "headRefName":"feature/diff","baseRefName":"main","headRefOid":"abc1234def",
      "author":{"login":"firas"},
      "comments":{"totalCount":0,"nodes":[]},
      "reviews":{"totalCount":0,"nodes":[]},
      "commits":{"totalCount":0,"nodes":[]},
      "lastCommit":{"nodes":[{"commit":{"statusCheckRollup":{"state":"SUCCESS"}}}]},
      "reviewThreads":{"totalCount":1,"nodes":[
        {"id":"T1","isResolved":false,"isOutdated":false,"path":"src/app.cs","line":12,
         "comments":{"nodes":[{"author":{"login":"salma"},"body":"Explain the shortcut in the docs.",
                              "createdAt":"2026-12-22T09:00:00Z","path":"src/app.cs","line":12}]}}
      ]},
      "reviewRequests":{"totalCount":2,"nodes":[
        {"requestedReviewer":{"login":"omar"}},
        {"requestedReviewer":{"name":"Core","slug":"core"}}
      ]}
    }}}}
    """;

    private static PullRequestReviewThread Thread(bool resolved, bool outdated) => new(
        "T1",
        resolved,
        outdated,
        "src/app.cs",
        12,
        new[]
        {
            new PullRequestThreadComment(
                "salma",
                new DateTimeOffset(2026, 12, 22, 9, 0, 0, TimeSpan.Zero),
                "Explain the shortcut in the docs.",
                "src/app.cs",
                12),
        });

    private static PullRequestDetail Detail()
    {
        var when = new DateTimeOffset(2026, 12, 22, 18, 30, 0, TimeSpan.Zero);

        return new PullRequestDetail(
            "octocat/hello-world",
            12,
            "Add the diff pane",
            "This adds the pane.",
            PullRequestState.Open,
            false,
            "firas",
            when,
            when,
            "feature/diff",
            "main",
            "abc1234def",
            10,
            2,
            1,
            ReviewDecision.Approved,
            PullRequestMergeable.Mergeable,
            PullRequestMergeState.Clean,
            PullRequestChecks.Success,
            PullRequestMergeMethod.Squash,
            Array.Empty<PullRequestComment>(),
            Array.Empty<PullRequestReview>(),
            Array.Empty<PullRequestCommit>(),
            Array.Empty<GhNvda.Services.Code.ChangedFile>());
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
