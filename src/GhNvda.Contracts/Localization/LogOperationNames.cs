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
}
