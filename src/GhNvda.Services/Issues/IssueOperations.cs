using GhNvda.Contracts.Localization;

namespace GhNvda.Services.Issues;

/// <summary>
/// The operation ids the issue screens log under. The value is what the log file stores, so it never
/// changes once shipped; the Arabic name is in the catalog under the matching Log.Operation key.
/// The ids themselves are the contracts' constants, so a log entry written by a screen and one written
/// by the shell cannot name the same operation two different ways.
/// </summary>
public static class IssueOperations
{
    /// <summary>Loading the issue list.</summary>
    public const string List = LogOperations.IssueList;

    /// <summary>Loading one issue with its comments.</summary>
    public const string Detail = LogOperations.IssueDetail;
}
