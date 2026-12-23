using GhNvda.Contracts.Localization;

namespace GhNvda.Services.Actions;

/// <summary>
/// The operation ids the Actions screens log under. The value is what the log file stores, so it never
/// changes once shipped; the Arabic name is in the catalog under the matching Log.Operation key.
/// </summary>
public static class ActionOperations
{
    /// <summary>Loading the list of workflow runs.</summary>
    public const string List = LogOperations.ActionList;

    /// <summary>Loading one run with its jobs and steps.</summary>
    public const string Run = LogOperations.ActionRun;
}
