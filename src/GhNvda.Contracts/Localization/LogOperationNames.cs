namespace GhNvda.Contracts.Localization;

/// <summary>
/// Maps a log operation id to the catalog string that names it in Arabic.
/// The reader shows the Arabic name when the id is known here, and the raw id when it is not, so a new
/// operation added by a later work package still shows up instead of disappearing.
/// </summary>
public static class LogOperationNames
{
    /// <summary>The Arabic name for an operation id, or null when the id is not in the table.</summary>
    public static string? NameOf(string operation) => operation switch
    {
        LogOperations.AppStartup => Ar.Log.Operation.AppStartup,
        LogOperations.AuthDeviceFlow => Ar.Log.Operation.AuthDeviceFlow,
        LogOperations.AuthToken => Ar.Log.Operation.AuthToken,
        LogOperations.AuthDemo => Ar.Log.Operation.AuthDemo,
        LogOperations.AuthSignOut => Ar.Log.Operation.AuthSignOut,
        LogOperations.ApiGraphQl => Ar.Log.Operation.ApiGraphQL,
        LogOperations.ApiRestGet => Ar.Log.Operation.ApiRestGet,
        LogOperations.ApiRestSend => Ar.Log.Operation.ApiRestSend,
        LogOperations.RepoList => Ar.Log.Operation.RepoList,
        LogOperations.LogRead => Ar.Log.Operation.LogRead,
        LogOperations.LogClear => Ar.Log.Operation.LogClear,
        LogOperations.IssueList => Ar.Log.Operation.IssueList,
        LogOperations.IssueDetail => Ar.Log.Operation.IssueDetail,
        LogOperations.CodeTree => Ar.Log.Operation.CodeTree,
        LogOperations.CodeFile => Ar.Log.Operation.CodeFile,
        LogOperations.Commit => Ar.Log.Operation.Commit,
        LogOperations.ActionList => Ar.Log.Operation.ActionList,
        LogOperations.ActionRun => Ar.Log.Operation.ActionRun,
        LogOperations.ActionLog => Ar.Log.Operation.ActionLog,
        LogOperations.ActionArtifacts => Ar.Log.Operation.ActionArtifacts,
        LogOperations.ActionArtifactDownload => Ar.Log.Operation.ActionArtifactDownload,
        LogOperations.ActionReRun => Ar.Log.Operation.ActionReRun,
        LogOperations.ActionReRunFailed => Ar.Log.Operation.ActionReRunFailed,
        LogOperations.ActionCancel => Ar.Log.Operation.ActionCancel,
        LogOperations.ReleaseList => Ar.Log.Operation.ReleaseList,
        LogOperations.ReleaseDetail => Ar.Log.Operation.ReleaseDetail,
        LogOperations.ReleaseDownload => Ar.Log.Operation.ReleaseDownload,
        LogOperations.NotificationList => Ar.Log.Operation.NotifyList,
        LogOperations.NotificationRead => Ar.Log.Operation.NotifyRead,
        LogOperations.NotificationOpen => Ar.Log.Operation.NotifyOpen,
        LogOperations.NotificationToasts => Ar.Log.Operation.NotifyToasts,
        LogOperations.SettingsSave => Ar.Log.Operation.Settings,
        LogOperations.Profile => Ar.Log.Operation.Profile,
        LogOperations.ProfileRepos => Ar.Log.Operation.ProfileRepos,
        LogOperations.IssueCompose => Ar.Log.Operation.IssueCompose,
        LogOperations.IssueCreate => Ar.Log.Operation.IssueCreate,
        LogOperations.IssueComment => Ar.Log.Operation.IssueComment,
        LogOperations.IssueCommentEdit => Ar.Log.Operation.IssueCommentEdit,
        LogOperations.IssueState => Ar.Log.Operation.IssueState,
        LogOperations.AssistantChat => Ar.Log.Operation.AssistantChat,
        LogOperations.AssistantModels => Ar.Log.Operation.AssistantModels,
        LogOperations.AssistantKey => Ar.Log.Operation.AssistantKey,
        LogOperations.PullRequestList => Ar.Log.Operation.PullRequestList,
        LogOperations.PullRequestDetail => Ar.Log.Operation.PullRequestDetail,
        LogOperations.PullRequestFiles => Ar.Log.Operation.PullRequestFiles,
        LogOperations.PullRequestReview => Ar.Log.Operation.PullRequestReview,
        LogOperations.PullRequestMerge => Ar.Log.Operation.PullRequestMerge,
        LogOperations.PullRequestBranches => Ar.Log.Operation.PullRequestBranches,
        LogOperations.PullRequestCreate => Ar.Log.Operation.PullRequestCreate,
        LogOperations.PullRequestLineComment => Ar.Log.Operation.PullRequestLineComment,
        LogOperations.PullRequestThread => Ar.Log.Operation.PullRequestThread,
        LogOperations.PullRequestReviewers => Ar.Log.Operation.PullRequestReviewers,
        LogOperations.SocialEngagement => Ar.Log.Operation.SocialEngagement,
        LogOperations.SocialStar => Ar.Log.Operation.SocialStar,
        LogOperations.SocialWatch => Ar.Log.Operation.SocialWatch,
        LogOperations.SocialFollow => Ar.Log.Operation.SocialFollow,
        LogOperations.SocialStarred => Ar.Log.Operation.SocialStarred,
        LogOperations.Search => Ar.Log.Operation.Search,
        LogOperations.CodeEditOpen => Ar.Log.Operation.CodeEditOpen,
        LogOperations.CodeCommit => Ar.Log.Operation.CodeCommit,
        LogOperations.ReleaseCreate => Ar.Log.Operation.ReleaseCreate,
        LogOperations.ReleaseUpdate => Ar.Log.Operation.ReleaseUpdate,
        LogOperations.ReleaseDelete => Ar.Log.Operation.ReleaseDelete,
        LogOperations.ReleaseAssetUpload => Ar.Log.Operation.ReleaseAssetUpload,
        LogOperations.RepositoryCreate => Ar.Log.Operation.RepositoryCreate,
        LogOperations.RepositoryFork => Ar.Log.Operation.RepositoryFork,
        LogOperations.RepositorySettings => Ar.Log.Operation.RepositorySettings,
        LogOperations.RepositoryCollaborators => Ar.Log.Operation.RepositoryCollaborators,
        LogOperations.CodeRefs => Ar.Log.Operation.CodeRefs,
        LogOperations.CodeCommits => Ar.Log.Operation.CodeCommits,
        LogOperations.CodeBlame => Ar.Log.Operation.CodeBlame,
        LogOperations.NotifyDone => Ar.Log.Operation.NotifyDone,
        LogOperations.NotifyUnsubscribe => Ar.Log.Operation.NotifyUnsubscribe,
        LogOperations.IssueEdit => Ar.Log.Operation.IssueEdit,
        LogOperations.IssueSubIssue => Ar.Log.Operation.IssueSubIssue,
        LogOperations.OrganizationList => Ar.Log.Operation.OrgList,
        LogOperations.OrganizationDetail => Ar.Log.Operation.OrgDetail,
        LogOperations.SecurityAlerts => Ar.Log.Operation.SecurityAlerts,
        LogOperations.DiscussionList => Ar.Log.Operation.DiscussionList,
        LogOperations.DiscussionDetail => Ar.Log.Operation.DiscussionDetail,
        LogOperations.DiscussionCompose => Ar.Log.Operation.DiscussionCompose,
        LogOperations.DiscussionCreate => Ar.Log.Operation.DiscussionCreate,
        LogOperations.DiscussionComment => Ar.Log.Operation.DiscussionComment,
        LogOperations.ProjectList => Ar.Log.Operation.ProjectList,
        LogOperations.ProjectDetail => Ar.Log.Operation.ProjectDetail,
        LogOperations.WikiPage => Ar.Log.Operation.WikiPage,
        LogOperations.WikiPages => Ar.Log.Operation.WikiPages,
        LogOperations.WikiPageCreate => Ar.Log.Operation.WikiPageCreate,
        LogOperations.WikiPageUpdate => Ar.Log.Operation.WikiPageUpdate,
        LogOperations.WikiPageDelete => Ar.Log.Operation.WikiPageDelete,
        LogOperations.GistList => Ar.Log.Operation.GistList,
        LogOperations.GistDetail => Ar.Log.Operation.GistDetail,
        LogOperations.GistCreate => Ar.Log.Operation.GistCreate,
        LogOperations.GistUpdate => Ar.Log.Operation.GistUpdate,
        LogOperations.AuthCli => Ar.Log.Operation.AuthCli,
        LogOperations.AuthRestore => Ar.Log.Operation.AuthRestore,
        LogOperations.UpdateCheck => Ar.Log.Operation.UpdateCheck,
        LogOperations.UpdateDownload => Ar.Log.Operation.UpdateDownload,
        _ => null,
    };
}

/// <summary>
/// The operation ids the app logs. Later work packages add their own ids as constants in their own
/// partial file; the value is what the log file stores, so it never changes once shipped.
/// </summary>
public static partial class LogOperations
{
    /// <summary>The app started.</summary>
    public const string AppStartup = "app.startup";

    /// <summary>A device-flow sign-in.</summary>
    public const string AuthDeviceFlow = "auth.deviceFlow";

    /// <summary>A pasted-token sign-in.</summary>
    public const string AuthToken = "auth.token";

    /// <summary>A placeholder sign-in that skips GitHub.</summary>
    public const string AuthDemo = "auth.demo";

    /// <summary>Signing out and removing the stored token.</summary>
    public const string AuthSignOut = "auth.signOut";

    /// <summary>One GraphQL request: query or mutation.</summary>
    public const string ApiGraphQl = "api.graphql";

    /// <summary>One REST GET, including the conditional request that answered 304.</summary>
    public const string ApiRestGet = "api.rest.get";

    /// <summary>One REST write.</summary>
    public const string ApiRestSend = "api.rest.send";

    /// <summary>Loading the repository list.</summary>
    public const string RepoList = "repo.list.load";

    /// <summary>Reading the log.</summary>
    public const string LogRead = "log.read";

    /// <summary>Clearing the log.</summary>
    public const string LogClear = "log.clear";

    /// <summary>A navigation step.</summary>
    public const string Navigation = "nav.goto";

    /// <summary>Loading the issue list. Added by WP3.</summary>
    public const string IssueList = "issue.list.load";

    /// <summary>Loading one issue. Added by WP3.</summary>
    public const string IssueDetail = "issue.detail.load";

    /// <summary>Loading one folder of a repository. Added by the code and actions pass.</summary>
    public const string CodeTree = "code.tree.load";

    /// <summary>Loading one file read-only. Added by the code and actions pass.</summary>
    public const string CodeFile = "code.file.load";

    /// <summary>Loading one commit with its changed files and diff. Added by the code and actions pass.</summary>
    public const string Commit = "commit.load";

    /// <summary>Loading the workflow runs of a repository. Added by the code and actions pass.</summary>
    public const string ActionList = "action.list.load";

    /// <summary>Loading one workflow run with its jobs and steps. Added by the code and actions pass.</summary>
    public const string ActionRun = "action.run.load";

    /// <summary>Reading the log of one job, or of one step of a job. Added by the Actions log and artifacts pass.</summary>
    public const string ActionLog = "action.log.read";

    /// <summary>Loading the artifacts one run left behind. Added by the Actions log and artifacts pass.</summary>
    public const string ActionArtifacts = "action.artifacts.load";

    /// <summary>Downloading one artifact. Added by the Actions log and artifacts pass.</summary>
    public const string ActionArtifactDownload = "action.artifact.download";

    /// <summary>Asking GitHub to run a whole run again. Added by the Actions log and artifacts pass.</summary>
    public const string ActionReRun = "action.rerun";

    /// <summary>Asking GitHub to run the failed jobs of a run again. Added by the Actions log and artifacts pass.</summary>
    public const string ActionReRunFailed = "action.rerun.failed";

    /// <summary>Asking GitHub to stop a running run. Added by the Actions log and artifacts pass.</summary>
    public const string ActionCancel = "action.cancel";

    /// <summary>Loading the releases or the tags of one repository. Added by the releases screen.</summary>
    public const string ReleaseList = "release.list.load";

    /// <summary>Loading one release with its files. Added by the releases screen.</summary>
    public const string ReleaseDetail = "release.detail.load";

    /// <summary>Downloading one file of a release. Added by the releases screen.</summary>
    public const string ReleaseDownload = "release.asset.download";

    /// <summary>Loading the notification list, on the screen and in the background poll.</summary>
    public const string NotificationList = "notify.list.load";

    /// <summary>Marking one notification, or every notification, as read.</summary>
    public const string NotificationRead = "notify.markRead";

    /// <summary>Opening the thing a notification is about.</summary>
    public const string NotificationOpen = "notify.open";

    /// <summary>The Windows notifications: the background poll and the switch that turns it on and off.</summary>
    public const string NotificationToasts = "notify.toasts";

    /// <summary>Saving one setting from the settings screen. Added by the settings pass.</summary>
    public const string SettingsSave = "settings.save";

    /// <summary>Loading one profile. Added by the profile pass.</summary>
    public const string Profile = "profile.load";

    /// <summary>Loading the repositories or the starred repositories of one profile.</summary>
    public const string ProfileRepos = "profile.repos.load";

    /// <summary>Loading the new-issue form's labels and assignable accounts.</summary>
    public const string IssueCompose = "issue.compose.options";

    /// <summary>Creating one issue.</summary>
    public const string IssueCreate = "issue.create";

    /// <summary>Adding one comment to an issue.</summary>
    public const string IssueComment = "issue.comment.add";

    /// <summary>Editing one of the account's own comments.</summary>
    public const string IssueCommentEdit = "issue.comment.edit";

    /// <summary>Closing or reopening one issue.</summary>
    public const string IssueState = "issue.state.set";

    /// <summary>One assistant turn: the request, its fallback attempts and how it ended. Added by the assistant pass.</summary>
    public const string AssistantChat = "assistant.chat";

    /// <summary>Reading a provider's model catalogue. Added by the assistant pass.</summary>
    public const string AssistantModels = "assistant.models";

    /// <summary>Saving, replacing or removing a provider key. Added by the assistant pass.</summary>
    public const string AssistantKey = "assistant.key";

    /// <summary>Loading the pull requests of a repository. Added by the pull-request pass.</summary>
    public const string PullRequestList = "pr.list.load";

    /// <summary>Loading one pull request with its conversation and commits. Added by the pull-request pass.</summary>
    public const string PullRequestDetail = "pr.detail.load";

    /// <summary>Loading the changed files of one pull request and their diffs. Added by the pull-request pass.</summary>
    public const string PullRequestFiles = "pr.files.load";

    /// <summary>Submitting a review on a pull request. Added by the pull-request pass.</summary>
    public const string PullRequestReview = "pr.review.submit";

    /// <summary>Merging a pull request. Added by the pull-request pass.</summary>
    public const string PullRequestMerge = "pr.merge";

    /// <summary>Reading the signed-in account's star, watch reason and owner relation to a repository.</summary>
    public const string SocialEngagement = "social.engagement.load";

    /// <summary>Starring or unstarring a repository.</summary>
    public const string SocialStar = "social.star.write";

    /// <summary>Changing the watch reason of a repository.</summary>
    public const string SocialWatch = "social.watch.write";

    /// <summary>Following or unfollowing a user account.</summary>
    public const string SocialFollow = "social.follow.write";

    /// <summary>Loading the list of starred repositories.</summary>
    public const string SocialStarred = "social.starred.load";

    /// <summary>Running one search over repositories, issues, pull requests or code.</summary>
    public const string Search = "search.run";

    /// <summary>Opening one file for editing: the read that carries its text and its blob hash.</summary>
    public const string CodeEditOpen = "code.edit.open";

    /// <summary>Committing one file's new text to a branch, which is also the push.</summary>
    public const string CodeCommit = "code.commit.save";

    /// <summary>Creating one release. Added by the releases and repositories write pass.</summary>
    public const string ReleaseCreate = "release.create";

    /// <summary>Editing one release: its name, its notes and the two flags. Added by the releases and repositories write pass.</summary>
    public const string ReleaseUpdate = "release.update";

    /// <summary>Deleting one release. Added by the releases and repositories write pass.</summary>
    public const string ReleaseDelete = "release.delete";

    /// <summary>Uploading one file to a release. Added by the releases and repositories write pass.</summary>
    public const string ReleaseAssetUpload = "release.asset.upload";

    /// <summary>Creating one repository in the signed-in account. Added by the releases and repositories write pass.</summary>
    public const string RepositoryCreate = "repo.create";

    /// <summary>Forking one repository into the signed-in account. Added by the releases and repositories write pass.</summary>
    public const string RepositoryFork = "repo.fork";

    /// <summary>Writing a repository's description, visibility and topics. Added by the releases and repositories write pass.</summary>
    public const string RepositorySettings = "repo.settings.save";

    /// <summary>Reading or changing who collaborates on a repository. Added by the releases and repositories write pass.</summary>
    public const string RepositoryCollaborators = "repo.collaborators.write";
    /// <summary>Reading the branches and tags a code screen can be switched to.</summary>
    public const string CodeRefs = "code.refs.load";

    /// <summary>Reading one page of commits: a branch's commits, or one file's history.</summary>
    public const string CodeCommits = "code.commits.load";

    /// <summary>Reading one file's blame, line by line.</summary>
    public const string CodeBlame = "code.blame.load";
    /// <summary>Marking one notification done, which is GitHub's own archive. Added by the notifications pass.</summary>
    public const string NotifyDone = "notify.done";

    /// <summary>Unsubscribing from one notification's thread. Added by the notifications pass.</summary>
    public const string NotifyUnsubscribe = "notify.unsubscribe";

    /// <summary>Editing an issue's title, body, labels or assignees. Added by the issues pass.</summary>
    public const string IssueEdit = "issue.edit";

    /// <summary>Adding or removing one sub-issue. Added by the issues pass.</summary>
    public const string IssueSubIssue = "issue.subissue.write";

    /// <summary>Loading the organizations the account belongs to. Added by the organizations pass.</summary>
    public const string OrganizationList = "org.list.load";

    /// <summary>Loading one organization with its repositories. Added by the organizations pass.</summary>
    public const string OrganizationDetail = "org.detail.load";

    /// <summary>Loading one kind of security alert for a repository. Added by the security pass.</summary>
    public const string SecurityAlerts = "security.alerts.load";
    /// <summary>Loading the discussions of one repository. Added by the community pass.</summary>
    public const string DiscussionList = "discussion.list.load";

    /// <summary>Loading one discussion with its thread. Added by the community pass.</summary>
    public const string DiscussionDetail = "discussion.detail.load";

    /// <summary>Loading the categories the new-discussion form offers. Added by the community pass.</summary>
    public const string DiscussionCompose = "discussion.compose.options";

    /// <summary>Starting one discussion. Added by the community pass.</summary>
    public const string DiscussionCreate = "discussion.create";

    /// <summary>Adding one comment, or one reply, to a discussion. Added by the community pass.</summary>
    public const string DiscussionComment = "discussion.comment.add";

    /// <summary>Loading the projects linked to one repository. Added by the community pass.</summary>
    public const string ProjectList = "project.list.load";

    /// <summary>Loading one project and the page of items it holds. Added by the community pass.</summary>
    public const string ProjectDetail = "project.detail.load";

    /// <summary>Reading one page of one repository's wiki. Added by the community pass.</summary>
    public const string WikiPage = "wiki.page.load";

    /// <summary>Reading the page list of one repository's wiki. Added by the wiki git pass.</summary>
    public const string WikiPages = "wiki.pages.load";

    /// <summary>Creating one wiki page. Added by the wiki git pass.</summary>
    public const string WikiPageCreate = "wiki.page.create";

    /// <summary>Saving a new text into one wiki page. Added by the wiki git pass.</summary>
    public const string WikiPageUpdate = "wiki.page.update";

    /// <summary>Deleting one wiki page. Added by the wiki git pass.</summary>
    public const string WikiPageDelete = "wiki.page.delete";

    /// <summary>Loading the signed-in account's gists. Added by the community pass.</summary>
    public const string GistList = "gist.list.load";

    /// <summary>Loading one gist with its files. Added by the community pass.</summary>
    public const string GistDetail = "gist.detail.load";

    /// <summary>Creating one gist. Added by the community pass.</summary>
    public const string GistCreate = "gist.create";

    /// <summary>Changing one gist's description or one of its files. Added by the community pass.</summary>
    public const string GistUpdate = "gist.update";

    /// <summary>Importing an authenticated session from the local GitHub CLI (gh).</summary>
    public const string AuthCli = "auth.cli";

    /// <summary>Restoring a previously saved session at startup.</summary>
    public const string AuthRestore = "auth.restore";

    /// <summary>Checking GitHub Releases for a newer version of the application.</summary>
    public const string UpdateCheck = "update.check";

    /// <summary>Downloading and launching an application update installer.</summary>
    public const string UpdateDownload = "update.download";
}
