namespace GhNvda.Contracts.Models;

/// <summary>
/// One row of the issue list. Frozen by WP0: the issue screen and the issue service both read it,
/// and neither may add a field the other does not expect.
/// </summary>
public sealed record IssueSummary(
    int Number,
    string Title,
    IssueState State,
    string AuthorLogin,
    DateTimeOffset UpdatedAt,
    IReadOnlyList<string> Labels,
    int CommentCount);

/// <summary>GitHub has exactly two issue states.</summary>
public enum IssueState
{
    Open,
    Closed,
}
