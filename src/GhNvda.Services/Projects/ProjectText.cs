using GhNvda.Contracts.Formatting;
using GhNvda.Contracts.Localization;

namespace GhNvda.Services.Projects;

/// <summary>
/// Every Arabic sentence a project screen shows, built in one place so it can be tested without a window
/// and so the list and the item screen never word the same fact differently.
/// </summary>
public static class ProjectText
{
    /// <summary>The line that names the repository a project list belongs to.</summary>
    public static string RepositoryLine(string fullName) =>
        Strings.Format(Ar.Project.List.Repository, Bidi.Isolate(fullName));

    /// <summary>Whether a project is open or closed, in one Arabic phrase.</summary>
    public static string StateName(ProjectState state) => state == ProjectState.Closed
        ? Ar.Project.View.State.Closed
        : Ar.Project.View.State.Open;

    /// <summary>Whether an item's own state is open or closed, in one Arabic phrase.</summary>
    public static string ItemStateName(string? state) =>
        string.Equals(state, "CLOSED", StringComparison.OrdinalIgnoreCase)
            ? Ar.Project.Item.State.Closed
            : Ar.Project.Item.State.Open;

    /// <summary>The accessible name of one project row.</summary>
    public static string DescribeRow(ProjectSummary project)
    {
        ArgumentNullException.ThrowIfNull(project);

        return Strings.Format(
            Ar.Project.List.Item.A11y,
            Bidi.Isolate(NumberText.Format(project.Number)),
            Bidi.Isolate(project.Title),
            StateName(project.State),
            NumberText.Format(project.ItemCount),
            Strings.Format(Ar.Project.List.Item.Updated, Bidi.Isolate(DateText.Format(project.UpdatedAt))));
    }

    /// <summary>
    /// The badges a project row carries: its state and whether it is public. Both are words, so nothing
    /// about a project is carried by a colour.
    /// </summary>
    public static IReadOnlyList<string> Badges(ProjectSummary project)
    {
        ArgumentNullException.ThrowIfNull(project);

        return new List<string>
        {
            StateName(project.State),
            project.Public ? Ar.Project.List.Item.Public : Ar.Project.List.Item.Private,
        };
    }

    /// <summary>
    /// The metadata block of the project screen: the state, whether it is public, its description, how many
    /// items it holds, and the names of the fields its board defines. One line per fact.
    /// </summary>
    public static IReadOnlyList<string> MetadataLines(ProjectDetail project)
    {
        ArgumentNullException.ThrowIfNull(project);

        return new List<string>
        {
            Strings.Format(Ar.Common.Label.Line, Ar.Project.View.State.Label, StateName(project.State)),
            Strings.Format(
                Ar.Common.Label.Line,
                Ar.Project.View.Items.Title,
                Strings.Format(Ar.Project.View.Items.Count, NumberText.Format(project.ItemCount))),
            Strings.Format(
                Ar.Common.Label.Line,
                Ar.Project.View.Description.Label,
                string.IsNullOrWhiteSpace(project.ShortDescription)
                    ? Ar.Project.View.Description.Empty
                    : project.ShortDescription!),
            Strings.Format(
                Ar.Common.Label.Line,
                Ar.Project.View.Fields.Label,
                project.FieldNames.Count == 0 ? Ar.Project.View.Fields.Empty : Bidi.Isolate(Join(project.FieldNames))),
        };
    }

    /// <summary>
    /// The title line of one item: what it is, its number when it has one, and its own title. A draft issue
    /// has no number, and saying "0" for one would be a fact GitHub never reported.
    /// </summary>
    public static string ItemTitle(ProjectItem item)
    {
        ArgumentNullException.ThrowIfNull(item);

        var kind = KindName(item.Kind);
        var number = item.Number ?? 0;

        return number > 0
            ? Strings.Format(
                Ar.Project.Item.Numbered,
                kind,
                Bidi.Isolate(NumberText.Format(number)),
                Bidi.Isolate(item.Title))
            : Strings.Format(Ar.Project.Item.Plain, kind, Bidi.Isolate(item.Title));
    }

    /// <summary>
    /// The metadata line of one item: its own state when it has one, then each field the project sets on
    /// it as "name: value". Nothing here is invented: an item with no field values has an empty line.
    /// </summary>
    public static string ItemMetadata(ProjectItem item)
    {
        ArgumentNullException.ThrowIfNull(item);

        var parts = new List<string>();

        if (item.Kind is ProjectItemKind.Issue or ProjectItemKind.PullRequest)
        {
            parts.Add(ItemStateName(item.State));
        }

        foreach (var field in item.Fields)
        {
            parts.Add(Strings.Format(Ar.Common.Label.Line, field.Name, Bidi.Isolate(field.Value)));
        }

        if (item.IsArchived)
        {
            parts.Add(Ar.Project.Item.Archived);
        }

        return string.Join(" · ", parts);
    }

    /// <summary>The accessible name of one item row: its title line and its metadata, as one sentence.</summary>
    public static string DescribeItem(ProjectItem item)
    {
        var title = ItemTitle(item);
        var metadata = ItemMetadata(item);

        return metadata.Length == 0 ? title : title + " · " + metadata;
    }

    /// <summary>The Arabic name of an item's kind. An unknown kind is named as an item, never guessed at.</summary>
    public static string KindName(ProjectItemKind kind) => kind switch
    {
        ProjectItemKind.Issue => Ar.Project.Item.Kind.Issue,
        ProjectItemKind.PullRequest => Ar.Project.Item.Kind.PullRequest,
        ProjectItemKind.DraftIssue => Ar.Project.Item.Kind.DraftIssue,
        ProjectItemKind.Redacted => Ar.Project.Item.Kind.Redacted,
        _ => Ar.Project.Item.Kind.Unknown,
    };

    /// <summary>The element id a screen restores focus to for this project.</summary>
    public static string FocusId(string projectId) => "project:" + projectId;

    /// <summary>The element id a screen restores focus to for one item.</summary>
    public static string ItemFocusId(int zeroBasedIndex) => "projectItem:" + NumberText.Format(zeroBasedIndex);

    /// <summary>Joins values with the Arabic comma the catalog defines, never a Latin one.</summary>
    public static string Join(IReadOnlyList<string> values) =>
        string.Join(Ar.Common.List.Separator + " ", values);
}
