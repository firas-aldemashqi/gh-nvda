using GhNvda.App.Shell;

namespace GhNvda.App.Screens.PullRequests;

/// <summary>The parameter of a pull-request list entry: which repository the list belongs to.</summary>
public sealed record PullRequestListParameter(string Owner, string Name)
{
    /// <summary>"owner/name", exactly as GitHub writes it.</summary>
    public string FullName => Owner + "/" + Name;
}

/// <summary>The parameter of a pull-request detail entry: which pull request, in which repository.</summary>
public sealed record PullRequestDetailParameter(string Owner, string Name, int Number)
{
    /// <summary>"owner/name", exactly as GitHub writes it.</summary>
    public string FullName => Owner + "/" + Name;
}

/// <summary>The screen ids the pull-request screens are built under.</summary>
public static class PullRequestScreenIds
{
    /// <summary>The pull requests of one repository, hosted in the list region.</summary>
    public const string List = ScreenIds.PullRequestsList;

    /// <summary>One pull request with its conversation, commits, files, review and merge, in the detail region.</summary>
    public const string Detail = ScreenIds.PullRequestDetail;
}
