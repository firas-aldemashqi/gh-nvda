using System.Net.Http;
using GhNvda.Contracts.Abstractions;
using GhNvda.Contracts.Models;
using GhNvda.Services.Actions;
using GhNvda.Services.Code;
using GhNvda.Services.Issues;
using GhNvda.Services.Notifications;
using GhNvda.Services.Profiles;
using GhNvda.Services.PullRequests;
using GhNvda.Services.Releases;
using GhNvda.Services.Search;
using GhNvda.Services.Social;

namespace GhNvda.Services.Sample;

/// <summary>
/// The sample session's services. Each one implements the interface its screen already consumes and reads
/// its rows from <see cref="SampleData"/>, so a screen needs no knowledge of the session: it asks for
/// repositories, issues or notifications and gets a page back, exactly as it does against GitHub.
///
/// What is deliberately not here: nothing reaches the network, nothing reads or writes a token, and no
/// write persists. A write in this session answers with the success shape the screen expects, because the
/// screen's job in a screenshot is to show what a success looks like; the rows it then re-reads are the
/// same fixed ones, and the status bar says the whole session is sample data.
/// </summary>
public sealed class SampleRepositories : IRepositoryService
{
    /// <inheritdoc />
    public Task<PagedResult<RepositorySummary>> GetMyRepositoriesAsync(PagedRequest request, CancellationToken ct) =>
        Task.FromResult(Page(Filter(request), SampleData.Repositories));

    /// <inheritdoc />
    public Task<RepositorySummary?> GetRepositoryAsync(string owner, string name, CancellationToken ct) =>
        Task.FromResult(SampleData.Repositories.FirstOrDefault(repository =>
            string.Equals(repository.OwnerLogin, owner, StringComparison.OrdinalIgnoreCase)
            && string.Equals(repository.Name, name, StringComparison.OrdinalIgnoreCase)));

    internal static PagedResult<T> Page<T>(PagedRequest request, IReadOnlyList<T> rows)
    {
        var size = request.PageSize <= 0 ? rows.Count : Math.Min(request.PageSize, rows.Count);
        var skip = request.Cursor is { Length: > 0 } cursor && int.TryParse(cursor, out var parsed) ? parsed : 0;

        if (skip >= rows.Count)
        {
            return new PagedResult<T>(Array.Empty<T>(), null, rows.Count);
        }

        var items = rows.Skip(skip).Take(size).ToList();
        var next = skip + items.Count;
        return new PagedResult<T>(items, next < rows.Count ? next.ToString() : null, rows.Count);
    }

    private static PagedRequest Filter(PagedRequest request) => request;
}

/// <summary>The issue surface of the sample session: the list, one issue with its comments, and the writes.</summary>
public sealed class SampleIssues : IIssueService
{
    /// <inheritdoc />
    public Task<PagedResult<IssueSummary>> GetIssuesAsync(string owner, string name, IssueQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);

        var rows = query.State is { } state
            ? SampleData.Issues.Where(issue => issue.State == state).ToList()
            : SampleData.Issues.ToList();

        rows = query.Sort switch
        {
            IssueSort.Oldest => rows.OrderBy(issue => issue.UpdatedAt).ToList(),
            IssueSort.MostCommented => rows.OrderByDescending(issue => issue.CommentCount).ToList(),
            IssueSort.Newest => rows.OrderByDescending(issue => issue.UpdatedAt).ToList(),
            _ => rows.OrderByDescending(issue => issue.UpdatedAt).ToList(),
        };

        return Task.FromResult(SampleRepositories.Page(query.Request, rows));
    }

    /// <inheritdoc />
    public Task<IssueDetail?> GetIssueAsync(string owner, string name, int number, CancellationToken ct)
    {
        var summary = SampleData.Issues.FirstOrDefault(issue => issue.Number == number)
            ?? SampleData.Issues[0];

        return Task.FromResult<IssueDetail?>(new IssueDetail(
            owner + "/" + name,
            summary.Number,
            summary.Title,
            summary.State,
            summary.State == IssueState.Closed ? IssueStateReason.Completed : null,
            summary.AuthorLogin,
            summary.UpdatedAt.AddDays(-2),
            summary.UpdatedAt,
            summary.Labels,
            new[] { SampleData.Viewer },
            "الإصدار 0.2.4",
            "أفتح الملف وأكبّر الخط، فينكسر السطر في منتصف الكلمة. المتوقع أن ينكسر عند المسافة.",
            SampleData.Comments,
            true));
    }

    /// <inheritdoc />
    public Task<IssueComposerOptions> GetComposerOptionsAsync(string owner, string name, CancellationToken ct) =>
        Task.FromResult(SampleData.ComposerOptions);

    /// <inheritdoc />
    public Task<CreatedIssue> CreateIssueAsync(string owner, string name, NewIssueDraft draft, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(draft);

        if (draft.IsMissingTitle)
        {
            throw new GitHubException(GitHubError.Create(
                GitHubErrorKind.Validation,
                IssueOperations.Create,
                "The draft has no title, and GitHub requires one."));
        }

        return Task.FromResult(new CreatedIssue(
            35,
            "https://github.com/" + owner + "/" + name + "/issues/35",
            draft.Labels,
            string.IsNullOrWhiteSpace(draft.Assignee) ? Array.Empty<string>() : new[] { draft.Assignee! }));
    }

    /// <inheritdoc />
    public Task<CreatedComment> AddCommentAsync(string owner, string name, int number, string body, CancellationToken ct) =>
        Task.FromResult(new CreatedComment(9100, "https://github.com/" + owner + "/" + name + "/issues/" + number + "#issuecomment-9100"));

    /// <inheritdoc />
    public Task UpdateCommentAsync(string owner, string name, long commentId, string body, CancellationToken ct) =>
        Task.CompletedTask;

    /// <inheritdoc />
    public Task SetIssueStateAsync(string owner, string name, int number, IssueState state, CancellationToken ct) =>
        Task.CompletedTask;
}

/// <summary>The notification inbox of the sample session.</summary>
public sealed class SampleNotifications : INotificationService
{
    /// <inheritdoc />
    public Task<PagedResult<NotificationSummary>> GetNotificationsAsync(NotificationQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);

        var rows = query.Filter == NotificationFilter.Unread
            ? SampleData.Notifications.Where(row => row.IsUnread).ToList()
            : SampleData.Notifications.ToList();

        return Task.FromResult(SampleRepositories.Page(query.Request, rows));
    }

    /// <inheritdoc />
    public Task MarkReadAsync(string id, CancellationToken ct) => Task.CompletedTask;

    /// <inheritdoc />
    public Task MarkAllReadAsync(CancellationToken ct) => Task.CompletedTask;
}

/// <summary>The releases and tags of the sample session.</summary>
public sealed class SampleReleases : IReleaseService
{
    /// <inheritdoc />
    public Task<PagedResult<ReleaseInfo>> GetReleasesAsync(string owner, string name, PagedRequest request, CancellationToken ct) =>
        Task.FromResult(SampleRepositories.Page(request, SampleData.Releases));

    /// <inheritdoc />
    public Task<PagedResult<TagInfo>> GetTagsAsync(string owner, string name, PagedRequest request, CancellationToken ct) =>
        Task.FromResult(SampleRepositories.Page(request, SampleData.Tags));

    /// <inheritdoc />
    public Task<ReleaseInfo?> GetReleaseAsync(string owner, string name, string tagName, CancellationToken ct) =>
        Task.FromResult<ReleaseInfo?>(SampleData.Releases.FirstOrDefault(release =>
            string.Equals(release.TagName, tagName, StringComparison.OrdinalIgnoreCase)) ?? SampleData.Releases[0]);
}

/// <summary>The code surface of the sample session: one tree, one file, one commit.</summary>
public sealed class SampleCode : ICodeService
{
    /// <inheritdoc />
    public Task<RepositoryTree?> GetTreeAsync(string owner, string name, string branch, string path, CancellationToken ct) =>
        Task.FromResult<RepositoryTree?>(new RepositoryTree(
            owner + "/" + name,
            string.IsNullOrWhiteSpace(branch) ? "main" : branch,
            path ?? string.Empty,
            SampleData.Tree));

    /// <inheritdoc />
    public Task<CodeFile?> GetFileAsync(string owner, string name, string branch, string path, CancellationToken ct) =>
        Task.FromResult<CodeFile?>(new CodeFile(
            owner + "/" + name,
            string.IsNullOrWhiteSpace(branch) ? "main" : branch,
            string.IsNullOrWhiteSpace(path) ? "README.md" : path,
            SampleData.ReadmeText.Length,
            CodeFileState.Text,
            SampleData.ReadmeText.Split('\n').Length - 1,
            SampleData.ReadmeText,
            SampleData.LastCommit));

    /// <inheritdoc />
    public Task<CommitDetail?> GetCommitAsync(string owner, string name, string sha, CancellationToken ct) =>
        Task.FromResult<CommitDetail?>(new CommitDetail(
            owner + "/" + name,
            string.IsNullOrWhiteSpace(sha) ? SampleData.LastCommit.Sha : sha,
            SampleData.LastCommit.Message,
            SampleData.LastCommit.AuthorLogin,
            SampleData.LastCommit.CommittedAt,
            18,
            2,
            new[]
            {
                new ChangedFile(
                    "src/GhNvda.App/Screens/Code/CodeFileView.xaml.cs",
                    CommitFileStatus.Modified,
                    18,
                    2,
                    "@@ -70,6 +70,22 @@\n     public IReadOnlyDictionary<KeyGesture, string> Shortcuts { get; } = new Dictionary<KeyGesture, string>\n     {\n         [new KeyGesture(Key.R, ModifierKeys.Control)] = Ar.Common.Refresh,\n+        [new KeyGesture(Key.E, ModifierKeys.Control | ModifierKeys.Shift)] = Ar.Code.File.Last,\n     };\n"),
            }));
}

/// <summary>The write side of the sample session's code surface: it opens a file and accepts a commit.</summary>
public sealed class SampleCodeEdits : ICodeEditService
{
    /// <inheritdoc />
    public Task<FileDraft?> OpenAsync(string owner, string name, string branch, string path, CancellationToken ct) =>
        Task.FromResult<FileDraft?>(new FileDraft(
            owner + "/" + name,
            string.IsNullOrWhiteSpace(branch) ? "main" : branch,
            string.IsNullOrWhiteSpace(path) ? "README.md" : path,
            "9f1c2ab",
            SampleData.ReadmeText.Length,
            CodeFileState.Text,
            SampleData.ReadmeText.Split('\n').Length - 1,
            SampleData.ReadmeText));

    /// <inheritdoc />
    public Task<FileCommitResult?> CommitAsync(FileCommitRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);

        return Task.FromResult<FileCommitResult?>(new FileCommitResult(
            "7bd41c9",
            request.Branch,
            request.Path,
            request.Message,
            SampleData.Now));
    }

    /// <inheritdoc />
    public Task<CreatedBranch?> CreateBranchAsync(string owner, string name, string branch, string source, CancellationToken ct) =>
        Task.FromResult<CreatedBranch?>(new CreatedBranch(branch, "9f1c2ab"));
}

/// <summary>The workflow runs of the sample session.</summary>
public sealed class SampleActions : IActionService
{
    /// <inheritdoc />
    public Task<PagedResult<WorkflowRunSummary>> GetRunsAsync(string owner, string name, PagedRequest request, CancellationToken ct) =>
        Task.FromResult(SampleRepositories.Page(request, SampleData.Runs));

    /// <inheritdoc />
    public Task<WorkflowRunDetail> GetRunAsync(string owner, string name, long runId, CancellationToken ct) =>
        Task.FromResult(SampleData.RunDetail);

    /// <inheritdoc />
    public Task<WorkflowDispatchResult?> DispatchWorkflowAsync(
        string owner,
        string name,
        string workflow,
        string branch,
        IReadOnlyDictionary<string, string>? inputs,
        CancellationToken ct) =>
        Task.FromResult<WorkflowDispatchResult?>(new WorkflowDispatchResult(
            SampleData.RunDetail.Id,
            "https://api.github.com/repos/" + owner + "/" + name + "/actions/runs/" + SampleData.RunDetail.Id,
            "https://github.com/" + owner + "/" + name + "/actions/runs/" + SampleData.RunDetail.Id));
}

/// <summary>The profiles of the sample session.</summary>
public sealed class SampleProfiles : IProfileService
{
    /// <inheritdoc />
    public Task<UserProfile?> GetProfileAsync(string? login, CancellationToken ct) =>
        Task.FromResult<UserProfile?>(SampleData.Profile);

    /// <inheritdoc />
    public Task<PagedResult<RepositorySummary>> GetOwnedRepositoriesAsync(string login, PagedRequest request, CancellationToken ct) =>
        Task.FromResult(SampleRepositories.Page(request, SampleData.Repositories));

    /// <inheritdoc />
    public Task<PagedResult<RepositorySummary>> GetStarredRepositoriesAsync(string login, PagedRequest request, CancellationToken ct) =>
        Task.FromResult(SampleRepositories.Page(request, SampleData.Repositories));
}

/// <summary>The pull requests of the sample session, with their review and merge writes.</summary>
public sealed class SamplePullRequests : IPullRequestService
{
    /// <inheritdoc />
    public Task<PagedResult<PullRequestSummary>> GetPullRequestsAsync(string owner, string name, PullRequestQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);

        var rows = query.State switch
        {
            PullRequestStateFilter.Open => SampleData.PullRequests.Where(row => row.State == PullRequestState.Open).ToList(),
            PullRequestStateFilter.Closed => SampleData.PullRequests.Where(row => row.State != PullRequestState.Open).ToList(),
            _ => SampleData.PullRequests.ToList(),
        };

        return Task.FromResult(SampleRepositories.Page(query.Request, rows));
    }

    /// <inheritdoc />
    public Task<PullRequestDetail?> GetPullRequestAsync(string owner, string name, int number, CancellationToken ct) =>
        Task.FromResult<PullRequestDetail?>(SampleData.PullRequestDetail with
        {
            RepositoryFullName = owner + "/" + name,
            Number = number <= 0 ? SampleData.PullRequestDetail.Number : number,
        });

    /// <inheritdoc />
    public Task<PullRequestReviewResult> SubmitReviewAsync(
        string owner,
        string name,
        int number,
        PullRequestReviewVerdict verdict,
        string body,
        CancellationToken ct) =>
        Task.FromResult(new PullRequestReviewResult(
            verdict switch
            {
                PullRequestReviewVerdict.Approve => PullRequestReviewState.Approved,
                PullRequestReviewVerdict.RequestChanges => PullRequestReviewState.ChangesRequested,
                _ => PullRequestReviewState.Commented,
            },
            SampleData.Viewer));

    /// <inheritdoc />
    public Task<PullRequestMergeResult> MergeAsync(
        string owner,
        string name,
        int number,
        PullRequestMergeMethod method,
        CancellationToken ct) =>
        Task.FromResult(new PullRequestMergeResult(true, "c4a90e2"));

    /// <inheritdoc />
    public Task<CreatedPullRequest?> CreatePullRequestAsync(
        string owner,
        string name,
        string head,
        string baseBranch,
        string title,
        string body,
        bool draft,
        CancellationToken ct) =>
        Task.FromResult<CreatedPullRequest?>(new CreatedPullRequest(
            SampleData.PullRequestDetail.Number,
            "https://github.com/" + owner + "/" + name + "/pull/" + SampleData.PullRequestDetail.Number,
            draft));
}

/// <summary>The search of the sample session: the fixed rows, filtered by kind.</summary>
public sealed class SampleSearch : ISearchService
{
    /// <inheritdoc />
    public Task<SearchPage> SearchAsync(SearchQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);

        if (string.IsNullOrWhiteSpace(query.Text))
        {
            throw new ArgumentException("A search needs words.", nameof(query));
        }

        var rows = SampleData.SearchHits.Where(hit => hit.Kind == query.Kind).ToList();
        return Task.FromResult(new SearchPage(SampleRepositories.Page(query.Request, rows), false));
    }
}

/// <summary>The star, watch and follow state of the sample session.</summary>
public sealed class SampleSocial : ISocialService
{
    /// <inheritdoc />
    public Task<RepositoryEngagement?> GetRepositoryEngagementAsync(string owner, string name, CancellationToken ct) =>
        Task.FromResult<RepositoryEngagement?>(SampleData.Engagement with { Owner = owner, Name = name });

    /// <inheritdoc />
    public Task<UserEngagement?> GetUserEngagementAsync(string login, CancellationToken ct) =>
        Task.FromResult<UserEngagement?>(SampleData.Follow with { Login = login });

    /// <inheritdoc />
    public Task<RepositoryEngagement> SetStarAsync(
        string owner,
        string name,
        bool starred,
        RepositoryEngagement current,
        CancellationToken ct) =>
        Task.FromResult((current ?? SampleData.Engagement) with
        {
            Owner = owner,
            Name = name,
            Starred = starred,
            StarCount = starred ? SampleData.Engagement.StarCount + 1 : SampleData.Engagement.StarCount,
        });

    /// <inheritdoc />
    public Task<RepositoryEngagement> SetWatchAsync(
        string owner,
        string name,
        WatchReason reason,
        RepositoryEngagement current,
        CancellationToken ct) =>
        Task.FromResult((current ?? SampleData.Engagement) with { Owner = owner, Name = name, Watch = reason });

    /// <inheritdoc />
    public Task<UserEngagement> SetFollowAsync(string login, bool following, UserEngagement current, CancellationToken ct) =>
        Task.FromResult((current ?? SampleData.Follow) with { Login = login, Following = following });

    /// <inheritdoc />
    public Task<StarredPage> GetStarredRepositoriesAsync(PagedRequest request, CancellationToken ct)
    {
        var page = SampleRepositories.Page(request, SampleData.Starred);
        return Task.FromResult(new StarredPage(page.Items, page.NextCursor, page.TotalCount, false));
    }
}
