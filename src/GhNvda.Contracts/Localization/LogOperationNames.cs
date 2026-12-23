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
        _ => null,
    };
}

/// <summary>
/// The operation ids the app logs. Later work packages add their own ids as constants in their own
/// partial file; the value is what the log file stores, so it never changes once shipped.
/// </summary>
public static class LogOperations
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
}
