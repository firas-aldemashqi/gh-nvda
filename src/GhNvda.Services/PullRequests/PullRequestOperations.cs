using GhNvda.Contracts.Localization;

namespace GhNvda.Services.PullRequests;

/// <summary>
/// The operation ids the pull-request screens log under. The value is what the log file stores, so it
/// never changes once shipped; the Arabic name is in the catalog under the matching Log.Operation key.
/// </summary>
public static class PullRequestOperations
{
    /// <summary>Loading the list of pull requests.</summary>
    public const string List = LogOperations.PullRequestList;

    /// <summary>Loading one pull request with its conversation, commits and files.</summary>
    public const string Detail = LogOperations.PullRequestDetail;

    /// <summary>Loading the changed files of one pull request and their diffs.</summary>
    public const string Files = LogOperations.PullRequestFiles;

    /// <summary>Submitting a review.</summary>
    public const string Review = LogOperations.PullRequestReview;

    /// <summary>Merging a pull request.</summary>
    public const string Merge = LogOperations.PullRequestMerge;
}
