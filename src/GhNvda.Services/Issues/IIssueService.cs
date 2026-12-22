using GhNvda.Contracts.Models;

namespace GhNvda.Services.Issues;

/// <summary>
/// The issue surface the shell needs: the issues of one repository, and one issue with its comments.
/// This interface lives in the services layer, not in the frozen contracts: WP3 owns the domain
/// services, and adding it here keeps <c>src/GhNvda.Contracts</c> untouched.
/// The implementation is WP2's API client; this wave ships the placeholder that fails loudly.
/// </summary>
public interface IIssueService
{
    /// <summary>
    /// One page of the issues of one repository, filtered and sorted as asked.
    /// A repository this account cannot see fails with <see cref="GitHubErrorKind.NotFound"/>.
    /// </summary>
    Task<PagedResult<IssueSummary>> GetIssuesAsync(string owner, string name, IssueQuery query, CancellationToken ct);

    /// <summary>One issue with its description and comments, or null when it is not visible to this account.</summary>
    Task<IssueDetail?> GetIssueAsync(string owner, string name, int number, CancellationToken ct);
}
