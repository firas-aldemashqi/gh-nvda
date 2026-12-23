using GhNvda.Contracts.Models;

namespace GhNvda.Services.Projects;

/// <summary>Whether a project is open or closed. GitHub reports it as a boolean named <c>closed</c>.</summary>
public enum ProjectState
{
    /// <summary>The project is open.</summary>
    Open,

    /// <summary>The project is closed.</summary>
    Closed,
}

/// <summary>What one project item is, which is what a reader needs before its title means anything.</summary>
public enum ProjectItemKind
{
    /// <summary>An issue in the project's repository.</summary>
    Issue,

    /// <summary>A pull request.</summary>
    PullRequest,

    /// <summary>A draft issue that exists only inside the project.</summary>
    DraftIssue,

    /// <summary>An item GitHub hides from this account.</summary>
    Redacted,

    /// <summary>A type this build does not know, which is said as itself rather than guessed at.</summary>
    Unknown,
}

/// <summary>
/// One project as the list shows it: its node id (which the item screen is addressed by), its number in the
/// owner's account, its title, whether it is open or closed and public or private, how many items it holds
/// and when it last changed.
/// https://docs.github.com/en/graphql/reference/objects#projectv2
/// </summary>
public sealed record ProjectSummary(
    string Id,
    int Number,
    string Title,
    ProjectState State,
    bool Public,
    int ItemCount,
    DateTimeOffset UpdatedAt,
    string Url);

/// <summary>
/// One field of one item, as the project's own board shows it: the field's name and its value already
/// rendered as text. A field whose value GitHub reports in a shape this build does not read is left out
/// rather than shown empty.
/// </summary>
public sealed record ProjectFieldValue(string Name, string Value);

/// <summary>
/// One item of a project: what it is, its number when it has one, its title, its state, and the field
/// values the project sets on it.
/// </summary>
public sealed record ProjectItem(
    string Id,
    ProjectItemKind Kind,
    int? Number,
    string Title,
    string? State,
    bool IsArchived,
    DateTimeOffset UpdatedAt,
    IReadOnlyList<ProjectFieldValue> Fields);

/// <summary>
/// One project with the facts its screen shows above the items: what it is, whether it is open, its
/// description, its address, how many items it holds, and the names of the fields its board defines so a
/// reader knows what the values on each item mean.
/// </summary>
public sealed record ProjectDetail(
    string Id,
    int Number,
    string Title,
    ProjectState State,
    bool Public,
    string? ShortDescription,
    string Url,
    int ItemCount,
    bool ViewerCanUpdate,
    IReadOnlyList<string> FieldNames);
