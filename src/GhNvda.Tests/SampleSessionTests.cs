using GhNvda.Contracts.Models;
using GhNvda.Services.Issues;
using GhNvda.Services.Notifications;
using GhNvda.Services.PullRequests;
using GhNvda.Services.Sample;
using GhNvda.Services.Search;
using Xunit;

namespace GhNvda.Tests;

/// <summary>
/// The sample session exists so a screen with rows can be photographed and read, which means a list that
/// comes back empty is the defect this file catches. Every list a screen reads is asked for its first page
/// and must hold at least three rows, and every detail pane is asked for one record and must be filled.
/// </summary>
public class SampleSessionTests
{
    private static CancellationToken Ct => CancellationToken.None;

    [Fact]
    public async Task TheRepositoryListHasRows()
    {
        var page = await new SampleRepositories().GetMyRepositoriesAsync(PagedRequest.First, Ct);

        Assert.True(page.Items.Count >= 3, "repositories: " + page.Items.Count);
        Assert.All(page.Items, repository => Assert.False(string.IsNullOrWhiteSpace(repository.Description)));
    }

    [Fact]
    public async Task TheIssueListAndOneIssueHaveRows()
    {
        var service = new SampleIssues();

        var page = await service.GetIssuesAsync("firas", "qalam", IssueQuery.First, Ct);
        Assert.True(page.Items.Count >= 3, "issues: " + page.Items.Count);

        var detail = await service.GetIssueAsync("firas", "qalam", page.Items[0].Number, Ct);
        Assert.NotNull(detail);
        Assert.False(string.IsNullOrWhiteSpace(detail!.Body));
        Assert.NotEmpty(detail.Comments);
        Assert.NotEmpty(detail.Labels);
        Assert.Contains(detail.Comments, comment => comment.ViewerDidAuthor && comment.Id > 0);
    }

    [Fact]
    public async Task TheNotificationInboxHasRows()
    {
        var service = new SampleNotifications();

        var unread = await service.GetNotificationsAsync(NotificationQuery.FirstPage(NotificationFilter.Unread), Ct);
        var all = await service.GetNotificationsAsync(NotificationQuery.FirstPage(NotificationFilter.All), Ct);

        Assert.True(unread.Items.Count >= 2, "unread notifications: " + unread.Items.Count);
        Assert.True(all.Items.Count >= 3, "notifications: " + all.Items.Count);
        Assert.All(all.Items, row => Assert.False(string.IsNullOrWhiteSpace(row.SubjectType)));
    }

    [Fact]
    public async Task TheReleasesAndTagsHaveRows()
    {
        var service = new SampleReleases();

        var releases = await service.GetReleasesAsync("firas", "qalam", PagedRequest.First, Ct);
        var tags = await service.GetTagsAsync("firas", "qalam", PagedRequest.First, Ct);

        Assert.True(releases.Items.Count >= 2, "releases: " + releases.Items.Count);
        Assert.True(tags.Items.Count >= 3, "tags: " + tags.Items.Count);
        Assert.All(releases.Items, release => Assert.NotEmpty(release.Assets));

        var detail = await service.GetReleaseAsync("firas", "qalam", releases.Items[0].TagName, Ct);
        Assert.NotNull(detail);
        Assert.NotEmpty(detail!.Assets);
        Assert.False(string.IsNullOrWhiteSpace(detail.Description));
    }

    [Fact]
    public async Task TheCodeTreeFileAndCommitAreFilled()
    {
        var service = new SampleCode();

        var tree = await service.GetTreeAsync("firas", "qalam", "main", string.Empty, Ct);
        Assert.NotNull(tree);
        Assert.True(tree!.Entries.Count >= 3, "tree entries: " + tree.Entries.Count);

        var file = await service.GetFileAsync("firas", "qalam", "main", "README.md", Ct);
        Assert.NotNull(file);
        Assert.Equal(Services.Code.CodeFileState.Text, file!.State);
        Assert.True(file.LineCount > 3);
        Assert.NotNull(file.LastCommit);

        var commit = await service.GetCommitAsync("firas", "qalam", file.LastCommit!.Sha, Ct);
        Assert.NotNull(commit);
        Assert.NotEmpty(commit!.Files);
        Assert.False(string.IsNullOrWhiteSpace(commit.Files[0].Patch));
    }

    [Fact]
    public async Task TheWorkflowRunsAndOneRunAreFilled()
    {
        var service = new SampleActions();

        var runs = await service.GetRunsAsync("firas", "qalam", PagedRequest.First, Ct);
        Assert.True(runs.Items.Count >= 3, "runs: " + runs.Items.Count);

        var detail = await service.GetRunAsync("firas", "qalam", runs.Items[0].Id, Ct);
        Assert.NotEmpty(detail.Jobs);
        Assert.All(detail.Jobs, job => Assert.NotEmpty(job.Steps));
    }

    [Fact]
    public async Task TheProfileAndItsTwoListsAreFilled()
    {
        var service = new SampleProfiles();

        var profile = await service.GetProfileAsync(null, Ct);
        Assert.NotNull(profile);
        Assert.True(profile!.RepositoryCount > 0);
        Assert.True(profile.StarredCount > 0);

        var owned = await service.GetOwnedRepositoriesAsync(profile.Login, PagedRequest.First, Ct);
        var starred = await service.GetStarredRepositoriesAsync(profile.Login, PagedRequest.First, Ct);

        Assert.True(owned.Items.Count >= 3, "owned repositories: " + owned.Items.Count);
        Assert.True(starred.Items.Count >= 3, "starred repositories: " + starred.Items.Count);
    }

    [Fact]
    public async Task ThePullRequestListAndOnePullRequestAreFilled()
    {
        var service = new SamplePullRequests();

        var page = await service.GetPullRequestsAsync("firas", "qalam", PullRequestQuery.First, Ct);
        Assert.True(page.Items.Count >= 2, "open pull requests: " + page.Items.Count);

        var detail = await service.GetPullRequestAsync("firas", "qalam", page.Items[0].Number, Ct);
        Assert.NotNull(detail);
        Assert.NotEmpty(detail!.Comments);
        Assert.NotEmpty(detail.Reviews);
        Assert.NotEmpty(detail.Commits);
        Assert.NotEmpty(detail.Files);
        Assert.False(string.IsNullOrWhiteSpace(detail.Files[0].Patch));
        Assert.False(string.IsNullOrWhiteSpace(detail.Body));
    }

    [Fact]
    public async Task EverySearchKindHasRows()
    {
        var service = new SampleSearch();

        foreach (var kind in Enum.GetValues<SearchKind>())
        {
            var page = await service.SearchAsync(new SearchQuery("نص", kind), Ct);
            Assert.True(page.Items.Count >= 2, kind + ": " + page.Items.Count);
            Assert.All(page.Items, hit => Assert.Equal(kind, hit.Kind));
        }
    }

    [Fact]
    public async Task TheSocialStateAndTheStarredListAreFilled()
    {
        var service = new SampleSocial();

        var engagement = await service.GetRepositoryEngagementAsync("firas", "qalam", Ct);
        Assert.NotNull(engagement);
        Assert.True(engagement!.Starred);

        var follow = await service.GetUserEngagementAsync("salma", Ct);
        Assert.NotNull(follow);

        var starred = await service.GetStarredRepositoriesAsync(PagedRequest.First, Ct);
        Assert.True(starred.Items.Count >= 3, "starred: " + starred.Items.Count);
    }

    [Fact]
    public async Task TheComposerOptionsAndTheFileEditorHaveRows()
    {
        var issues = new SampleIssues();
        var options = await issues.GetComposerOptionsAsync("firas", "qalam", Ct);
        Assert.NotEmpty(options.Labels);
        Assert.NotEmpty(options.Assignees);

        var edits = new SampleCodeEdits();
        var draft = await edits.OpenAsync("firas", "qalam", "main", "README.md", Ct);
        Assert.NotNull(draft);
        Assert.True(draft!.IsEditable);
        Assert.False(string.IsNullOrWhiteSpace(draft.Text));

        var commit = await edits.CommitAsync(
            new Services.Code.FileCommitRequest("firas", "qalam", "README.md", "main", draft.BlobSha, draft.Text, "تعديل"),
            Ct);
        Assert.NotNull(commit);
        Assert.False(string.IsNullOrWhiteSpace(commit!.Sha));
    }

    [Fact]
    public void TheSessionSaysItIsSampleData()
    {
        // The status bar reads this key on every screen of the session, so it must exist and be Arabic.
        var banner = GhNvda.Contracts.Localization.Ar.App.Sample.Banner;

        Assert.False(string.IsNullOrWhiteSpace(banner));
        Assert.Contains(banner, character => character >= '\u0600' && character <= '\u06FF');
    }
}
