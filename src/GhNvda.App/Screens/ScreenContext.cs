using System.Windows;
using GhNvda.Contracts.Abstractions;
using GhNvda.Contracts.Logging;
using GhNvda.Contracts.Models;
using GhNvda.Contracts.Navigation;
using GhNvda.Services.Actions;
using GhNvda.Services.Assistant;
using GhNvda.Services.Code;
using GhNvda.Services.Discussions;
using GhNvda.Services.Gists;
using GhNvda.Services.Issues;
using GhNvda.Services.Notifications;
using GhNvda.Services.Organizations;
using GhNvda.Services.Security;
using GhNvda.Services.Profiles;
using GhNvda.Services.Projects;
using GhNvda.Services.Releases;
using GhNvda.Services.PullRequests;
using GhNvda.Services.Repositories;
using GhNvda.Services.Search;
using GhNvda.Services.Social;
using GhNvda.Services.Updates;
using GhNvda.Services.Wiki;

namespace GhNvda.App.Screens;

/// <summary>
/// What every screen is handed instead of the whole composition root: the services it may read, the
/// way to ask the shell to navigate, and the way to tell the shell which element holds focus so coming
/// back lands on the same row. The shell fills in the last two the moment it exists.
/// </summary>
public sealed class ScreenContext
{
    /// <summary>Creates the context over the services the screens read.</summary>
    public ScreenContext(
        IOperationRunner runner,
        IAppLogger logger,
        IErrorLogReader logReader,
        IRepositoryService repositories,
        IIssueService issues,
        IAuthService auth,
        ITokenStore tokens,
        ICodeService code,
        IActionService actions,
        IReleaseService releases,
        IAssetDownloader downloads,
        INotificationService notifications,
        IAppSettings settings,
        IToastPublisher toasts,
        IProfileService profiles,
        ICodeEditService edits,
        ISearchService search,
        ISocialService social,
        IPullRequestService pullRequests,
        IOrganizationService organizations,
        ISecurityService security,
        AssistantSession assistant,
        AgentToolRunner tools,
        IActionDownloader actionDownloads,
        IReleaseWriteService releaseWrites,
        IRepositoryWriteService repositoryWrites,
        IAssetUploader uploads,
        IDiscussionService discussions,
        IProjectService projects,
        IWikiService wiki,
        IGistService gists)
    {
        Auth = auth;
        Tokens = tokens;
        Runner = runner;
        Logger = logger;
        LogReader = logReader;
        Repositories = repositories;
        Issues = issues;
        Code = code;
        Actions = actions;
        Releases = releases;
        Downloads = downloads;
        Notifications = notifications;
        Settings = settings;
        Toasts = toasts;
        Profiles = profiles;
        Edits = edits;
        Search = search;
        Social = social;
        PullRequests = pullRequests;
        Organizations = organizations;
        Security = security;
        Assistant = assistant;
        Tools = tools;
        ActionDownloads = actionDownloads;
        ReleaseWrites = releaseWrites;
        RepositoryWrites = repositoryWrites;
        Uploads = uploads;
        Discussions = discussions;
        Projects = projects;
        Wiki = wiki;
        Gists = gists;
    }

    /// <summary>Runs an operation between two log entries and records its failure.</summary>
    public IOperationRunner Runner { get; }

    /// <summary>The log a screen writes to when it catches something itself.</summary>
    public IAppLogger Logger { get; }

    /// <summary>The log the log screen reads.</summary>
    public IErrorLogReader LogReader { get; }

    /// <summary>The repository list and one repository.</summary>
    public IRepositoryService Repositories { get; }

    /// <summary>The issues of one repository and one issue.</summary>
    public IIssueService Issues { get; }

    /// <summary>Sign-in and sign-out, for the account panel.</summary>
    public IAuthService Auth { get; }

    /// <summary>Where the account's token lives. The panel reads it to describe it, never to show it.</summary>
    public ITokenStore Tokens { get; }

    /// <summary>Auto-updater checking public GitHub Releases matching the installed edition.</summary>
    public GitHubUpdateService? Updates { get; init; }

    /// <summary>The tree and files of one repository, and one commit with its diff.</summary>
    public ICodeService Code { get; }

    /// <summary>The workflow runs of one repository, and one run with its jobs and steps.</summary>
    public IActionService Actions { get; }

    /// <summary>
    /// Reads the log of one job or one step and brings an artifact of a run down. Both leave the JSON API
    /// for a redirect to a storage host, so they are not part of <see cref="Actions"/>.
    /// </summary>
    public IActionDownloader ActionDownloads { get; }

    /// <summary>The releases and tags of one repository, and one release with its files.</summary>
    public IReleaseService Releases { get; }

    /// <summary>Brings one release file to this machine, reporting bytes as they arrive.</summary>
    public IAssetDownloader Downloads { get; }

    /// <summary>
    /// The write side of the releases surface: creating a release, editing one, deleting one. Only the
    /// release form and the release detail screen are handed this, so a screen that only lists releases
    /// cannot publish one.
    /// </summary>
    public IReleaseWriteService ReleaseWrites { get; }

    /// <summary>
    /// The write side of the repository surface: creating a repository, forking one, its settings and its
    /// collaborators.
    /// </summary>
    public IRepositoryWriteService RepositoryWrites { get; }

    /// <summary>Sends one file from this machine to a release, reporting bytes as they go.</summary>
    public IAssetUploader Uploads { get; }

    /// <summary>The notification inbox, for the screen and for the background poll.</summary>
    public INotificationService Notifications { get; }

    /// <summary>Per-user settings, including the switch that turns Windows notifications on and off.</summary>
    public IAppSettings Settings { get; }

    /// <summary>Whether this machine can raise a Windows notification, and how one is raised.</summary>
    public IToastPublisher Toasts { get; }

    /// <summary>One profile, and the two repository lists a profile shows.</summary>
    public IProfileService Profiles { get; }

    /// <summary>
    /// The write side of the code surface: opening one file for editing and committing its new text.
    /// Only the editing screen is handed this, so a screen that only reads cannot write.
    /// </summary>
    public ICodeEditService Edits { get; }

    /// <summary>The pull requests of one repository, one of them with its conversation and files, a review and a merge.</summary>
    public IPullRequestService PullRequests { get; }

    /// <summary>The star, the watch reason and the owner follow of one repository, and the starred list.</summary>
    public ISocialService Social { get; }

    /// <summary>The organizations the account belongs to, and one organization with its repositories.</summary>
    public IOrganizationService Organizations { get; }

    /// <summary>The three security alert lists of one repository.</summary>
    public ISecurityService Security { get; }

    /// <summary>One search field over repositories, issues, pull requests and code.</summary>
    public ISearchService Search { get; }

    /// <summary>The discussions of one repository, one discussion with its thread, and the two writes.</summary>
    public IDiscussionService Discussions { get; }

    /// <summary>The projects linked to one repository, and the items of one project.</summary>
    public IProjectService Projects { get; }

    /// <summary>The page list and pages of one repository's wiki, and the three writes that change it.</summary>
    public IWikiService Wiki { get; }

    /// <summary>The signed-in account's gists, one gist with its files, and the two writes.</summary>
    public IGistService Gists { get; }

    /// <summary>The assistant: one conversation, three providers and the fallback rules between them.</summary>
    public AssistantSession Assistant { get; }

    /// <summary>
    /// The assistant's GitHub actions, behind the permission gate. Nothing reaches it until a provider can
    /// ask for a tool and the user has granted what the call needs.
    /// </summary>
    public AgentToolRunner Tools { get; }

    /// <summary>
    /// The text the user is looking at, as the last screen that had any published it. The shell fills
    /// this in; a screen that has nothing to give leaves it alone, so opening the assistant never loses
    /// the file or the diff the three ready actions work on.
    /// </summary>
    public Func<AssistantContext?> CurrentAssistantContext { get; set; } = () => null;

    /// <summary>
    /// True when every service behind this context answers from the sample session's fixed rows instead of
    /// GitHub. The shell reads it to say so in the status bar; a screen never has to branch on it.
    /// </summary>
    public bool IsSampleSession { get; init; }

    /// <summary>The account this shell was opened for. The shell fills it in; the panel reads it.</summary>
    public AccountInfo? Account { get; set; }

    /// <summary>Asks the shell to go somewhere. The shell owns the navigation service.</summary>
    public Func<NavigationEntry, Task> Navigate { get; set; } = _ => Task.CompletedTask;

    /// <summary>Tells the shell which element the user is on, so back and forward can restore it.</summary>
    public Action<string?> RecordFocus { get; set; } = _ => { };

    /// <summary>
    /// True when the shell was opened by the demo session, which is not a GitHub sign-in. The screens
    /// then say in Arabic that there is no account, instead of asking GitHub for data that cannot come:
    /// a demo shell has no token, so every request would fail with a dialog over the shell.
    /// </summary>
    public bool IsDemoSession { get; set; }
}

/// <summary>
/// A screen that can put focus back on a named element. The shell asks for this after a back or a
/// forward step, with the id the entry was carrying, so the reader lands where they left rather than
/// at the top of the list.
/// </summary>
public interface IFocusTarget
{
    /// <summary>Focuses the element with this id. Returns false when the screen no longer has it.</summary>
    bool FocusElement(string elementId);
}

/// <summary>The parameter of an issue list entry: which repository the list belongs to.</summary>
public sealed record IssueListParameter(string Owner, string Name)
{
    /// <summary>"owner/name", exactly as GitHub writes it.</summary>
    public string FullName => Owner + "/" + Name;
}

/// <summary>
/// The parameter of a profile entry: whose profile, or null for the signed-in account. A profile is
/// opened three ways and they all land here: the sidebar's own section, the author of an issue, and the
/// owner of a repository row.
/// </summary>
public sealed record ProfileParameter(string? Login)
{
    /// <summary>The signed-in account's own profile, which GitHub answers through its viewer.</summary>
    public static ProfileParameter Viewer { get; } = new ProfileParameter((string?)null);
}

/// <summary>The parameter of a release list entry: which repository the list belongs to.</summary>
public sealed record ReleaseListParameter(string Owner, string Name)
{
    /// <summary>"owner/name", exactly as GitHub writes it.</summary>
    public string FullName => Owner + "/" + Name;
}

/// <summary>The parameter of a release detail entry: which release, in which repository.</summary>
public sealed record ReleaseDetailParameter(string Owner, string Name, string TagName)
{
    /// <summary>"owner/name", exactly as GitHub writes it.</summary>
    public string FullName => Owner + "/" + Name;
}

/// <summary>The parameter of an issue detail entry: which issue, in which repository.</summary>
public sealed record IssueDetailParameter(string Owner, string Name, int Number)
{
    /// <summary>"owner/name", exactly as GitHub writes it.</summary>
    public string FullName => Owner + "/" + Name;
}
