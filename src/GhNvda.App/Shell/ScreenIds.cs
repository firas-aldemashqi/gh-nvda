namespace GhNvda.App.Shell;

/// <summary>
/// The screen ids the shell knows how to build. Later work packages add their ids here and one case in
/// <see cref="ScreenFactory"/>; nothing else in the shell changes when a screen is added.
/// </summary>
public static class ScreenIds
{
    /// <summary>The repository list. Built in this wave.</summary>
    public const string RepositoriesList = "repositories.list";

    /// <summary>The issues of one repository. Built by WP3.</summary>
    public const string IssuesList = "issues.list";

    /// <summary>One issue, hosted in the detail region. Built by WP3.</summary>
    public const string IssueDetail = "issues.detail";

    /// <summary>The tree of one repository. Built by the code and actions pass.</summary>
    public const string CodeTree = "code.tree";

    /// <summary>One file, read-only. Built by the code and actions pass.</summary>
    public const string CodeFile = "code.file";

    /// <summary>One commit with its changed files and diff. Built by the code and actions pass.</summary>
    public const string Commit = "code.commit";

    /// <summary>One file being edited, with the review and commit step inside it. Built by the file editing pass.</summary>
    public const string CodeEdit = "code.edit";

    /// <summary>A branch's commits, or one file's history, hosted in the detail region.</summary>
    public const string CodeCommits = "code.commits";

    /// <summary>One file's blame, line by line, hosted in the detail region.</summary>
    public const string CodeBlame = "code.blame";

    /// <summary>The workflow runs of one repository. Built by the code and actions pass.</summary>
    public const string ActionRuns = "actions.runs";

    /// <summary>One workflow run with its jobs and steps. Built by the code and actions pass.</summary>
    public const string ActionRun = "actions.run";

    /// <summary>The releases and tags of one repository. Built by the releases screen.</summary>
    public const string ReleasesList = "releases.list";

    /// <summary>One release with its files, hosted in the detail region.</summary>
    public const string ReleaseDetail = "releases.detail";

    /// <summary>The release form: a new release, or an existing one being edited. Added by the releases and repositories write pass.</summary>
    public const string ReleaseCompose = "releases.compose";

    /// <summary>The new-repository form, hosted in the detail region. Added by the releases and repositories write pass.</summary>
    public const string RepositoryCompose = "repositories.compose";

    /// <summary>One repository's settings: description, visibility and topics. Added by the releases and repositories write pass.</summary>
    public const string RepositorySettings = "repositories.settings";

    /// <summary>One repository's collaborators and their permissions. Added by the releases and repositories write pass.</summary>
    public const string RepositoryCollaborators = "repositories.collaborators";

    /// <summary>
    /// One profile: the signed-in account's own, or any user the app links to. Built by the profile pass.
    /// </summary>
    public const string Profile = "profile.view";

    /// <summary>The notification inbox, hosted in the list region.</summary>
    public const string NotificationsList = "notifications.list";

    // merge: the sidebar's Settings node in ShellView.Sections points at this id, and the factory
    // builds the screen for it. If the merge rewrites that list, keep the node on ScreenIds.Settings.

    /// <summary>The settings screen: one row per setting the app reads. Built by the settings pass.</summary>
    public const string Settings = "settings.app";

    /// <summary>The new-issue form, hosted in the detail region. Built by the issue-writing pass.</summary>
    public const string IssueCompose = "issues.compose";

    /// <summary>The edit form of one existing issue, hosted in the detail region.</summary>
    public const string IssueEdit = "issues.edit";

    /// <summary>The organizations the account belongs to, hosted in the list region.</summary>
    public const string OrganizationsList = "organizations.list";

    /// <summary>One organization with its repositories, hosted in the detail region.</summary>
    public const string OrganizationDetail = "organizations.detail";

    /// <summary>The security alerts of one repository, hosted in the list region.</summary>
    public const string SecurityAlerts = "security.list";

    /// <summary>The pull requests of one repository. Built by the pull-request pass.</summary>
    public const string PullRequestsList = "pr.list";

    /// <summary>One pull request with its conversation, commits, files, review and merge. Built by the pull-request pass.</summary>
    public const string PullRequestDetail = "pr.detail";

    /// <summary>The new-pull-request form, hosted in the detail region. Built by the pull-request pass.</summary>
    public const string PullRequestCompose = "pr.compose";

    /// <summary>One repository's star, watch reason and owner follow, with its toggles.</summary>
    public const string RepositoryDetail = "repository.detail";

    /// <summary>The repositories the account has starred. Added by the social pass.</summary>
    public const string StarredList = "starred.list";

    /// <summary>The results of one search, hosted in the list region. Built by the search pass.</summary>
    public const string SearchResults = "search.results";

    /// <summary>The assistant: transcript, message field and the three ready actions.</summary>
    public const string Assistant = "assistant.chat";

    /// <summary>The discussions of one repository, with its categories. Built by the community pass.</summary>
    public const string DiscussionsList = "discussions.list";

    /// <summary>One discussion with its thread, hosted in the detail region. Built by the community pass.</summary>
    public const string DiscussionDetail = "discussions.detail";

    /// <summary>The new-discussion form, hosted in the detail region. Built by the community pass.</summary>
    public const string DiscussionCompose = "discussions.compose";

    /// <summary>The projects linked to one repository. Built by the community pass.</summary>
    public const string ProjectsList = "projects.list";

    /// <summary>One project with its items, hosted in the detail region. Built by the community pass.</summary>
    public const string ProjectDetail = "projects.detail";

    /// <summary>One page of one repository's wiki. Built by the community pass.</summary>
    public const string WikiPage = "wiki.page";

    /// <summary>The signed-in account's gists. Built by the community pass.</summary>
    public const string GistsList = "gists.list";

    /// <summary>One gist with its files and the edit panel, hosted in the detail region. Built by the community pass.</summary>
    public const string GistDetail = "gists.detail";

    /// <summary>The new-gist form, hosted in the detail region. Built by the community pass.</summary>
    public const string GistCompose = "gists.compose";

    /// <summary>The in-app log reader. Built in this wave.</summary>
    public const string ErrorLog = "log.list";

    /// <summary>The accounts panel: who is signed in, what the token can do, and what can be done to it.</summary>
    public const string Accounts = "accounts.panel";

    /// <summary>A section this wave does not build yet.</summary>
    public const string NotBuilt = "notBuilt";
}
