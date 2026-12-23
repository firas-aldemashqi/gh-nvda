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

/// <summary>
/// The parameter of a new-pull-request entry: which repository, and the two branches when the caller
/// already knows them. A caller that knows nothing passes nothing and the form opens on the repository's
/// default branch as its base; a caller that came from one branch preselects it.
/// </summary>
public sealed record PullRequestComposeParameter(string Owner, string Name, string? Head = null, string? Base = null)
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

    /// <summary>The new-pull-request form, hosted in the detail region.</summary>
    public const string Compose = ScreenIds.PullRequestCompose;
}
