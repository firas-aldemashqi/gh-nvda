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

    /// <summary>Reading the log of one job or of one step of a job.</summary>
    public const string Log = LogOperations.ActionLog;

    /// <summary>Loading the artifacts one run left behind.</summary>
    public const string Artifacts = LogOperations.ActionArtifacts;

    /// <summary>Downloading one artifact.</summary>
    public const string ArtifactDownload = LogOperations.ActionArtifactDownload;

    /// <summary>Asking GitHub to run a whole run again.</summary>
    public const string ReRun = LogOperations.ActionReRun;

    /// <summary>Asking GitHub to run the failed jobs of a run again.</summary>
    public const string ReRunFailed = LogOperations.ActionReRunFailed;

    /// <summary>Asking GitHub to stop a running run.</summary>
    public const string Cancel = LogOperations.ActionCancel;
}
