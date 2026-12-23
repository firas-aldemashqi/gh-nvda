using System.Globalization;
using GhNvda.Contracts.Abstractions;
using GhNvda.Contracts.Formatting;
using GhNvda.Contracts.Models;

namespace GhNvda.Services.Projects;

/// <summary>
/// Projects through GitHub's GraphQL API, which is where Projects V2 lives:
///   Repository.projectsV2(first, after) -> ProjectV2Connection
///   ProjectV2.items(first, after) -> ProjectV2ItemConnection
///   ProjectV2Item.content -> ProjectV2ItemContent (Issue, PullRequest or DraftIssue)
///   ProjectV2Item.fieldValues(first) -> ProjectV2ItemFieldValueConnection
/// https://docs.github.com/en/graphql/reference/projects
/// https://docs.github.com/en/issues/planning-and-tracking-with-projects/automating-your-project/using-the-api-to-manage-projects
///
/// Three facts shape this file:
///   an item's content is a union, so the query names the three shapes the app can show and an item of
///   another shape reads as an item of an unknown kind rather than as an empty row;
///   a field value is a union too, and only the four value kinds whose text is unambiguous are read: text,
///   number, date and single select. A value of another kind is left out, because half a value read as if
///   it were the whole one is worse than a value that is not there;
///   items are addressed by the project's node id, never by its number, which is unique per owner and not
///   per repository.
/// </summary>
public sealed class GitHubProjectService : IProjectService
{
    /// <summary>How many rows one request asks for; GitHub's ceiling for a connection.</summary>
    private const int MaxPageSize = 100;

    private const string ProjectsQuery = @"
query RepositoryProjects($owner: String!, $name: String!, $first: Int!, $after: String) {
  repository(owner: $owner, name: $name) {
    projectsV2(first: $first, after: $after) {
      totalCount
      pageInfo { hasNextPage endCursor }
      nodes {
        id
        number
        title
        closed
        public
        updatedAt
        url
        items { totalCount }
      }
    }
  }
}";

    private const string ProjectQuery = @"
query ProjectIdentity($projectId: ID!) {
  node(id: $projectId) {
    ... on ProjectV2 {
      id
      number
      title
      closed
      public
      shortDescription
      url
      viewerCanUpdate
      items { totalCount }
      fields(first: 20) {
        nodes {
          ... on ProjectV2FieldCommon { name }
        }
      }
    }
  }
}";

    private const string ItemsQuery = @"
query ProjectItems($projectId: ID!, $first: Int!, $after: String) {
  node(id: $projectId) {
    ... on ProjectV2 {
      items(first: $first, after: $after) {
        totalCount
        pageInfo { hasNextPage endCursor }
        nodes {
          id
          type
          isArchived
          updatedAt
          content {
            ... on Issue { number title state }
            ... on PullRequest { number title state }
            ... on DraftIssue { title }
          }
          fieldValues(first: 20) {
            nodes {
              ... on ProjectV2ItemFieldTextValue { text field { ... on ProjectV2FieldCommon { name } } }
              ... on ProjectV2ItemFieldNumberValue { number field { ... on ProjectV2FieldCommon { name } } }
              ... on ProjectV2ItemFieldDateValue { date field { ... on ProjectV2FieldCommon { name } } }
              ... on ProjectV2ItemFieldSingleSelectValue { name field { ... on ProjectV2FieldCommon { name } } }
            }
          }
        }
      }
    }
  }
}";

    private readonly IGitHubClient _client;

    /// <summary>Creates the service over the one API client.</summary>
    public GitHubProjectService(IGitHubClient client)
    {
        _client = client;
    }

    /// <inheritdoc />
    public async Task<PagedResult<ProjectSummary>> GetProjectsAsync(
        string owner,
        string name,
        PagedRequest request,
        CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(owner);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(request);

        var variables = new Dictionary<string, object?>
        {
            ["owner"] = owner,
            ["name"] = name,
            ["first"] = Math.Clamp(request.PageSize, 1, MaxPageSize),
            ["after"] = request.Cursor,
        };

        var data = await _client
            .QueryAsync<ProjectsData>(ProjectsQuery, variables, ct)
            .ConfigureAwait(false);

        var connection = data.Repository?.ProjectsV2;

        if (connection is null)
        {
            return PagedResult<ProjectSummary>.Empty;
        }

        var items = new List<ProjectSummary>();

        foreach (var node in connection.Nodes ?? new List<ProjectNode>())
        {
            if (string.IsNullOrEmpty(node.Id))
            {
                continue;
            }

            items.Add(new ProjectSummary(
                node.Id!,
                node.Number,
                node.Title ?? string.Empty,
                node.Closed ? ProjectState.Closed : ProjectState.Open,
                node.Public,
                node.Items?.TotalCount ?? 0,
                node.UpdatedAt,
                node.Url ?? string.Empty));
        }

        var next = connection.PageInfo is { HasNextPage: true } ? connection.PageInfo.EndCursor : null;

        return new PagedResult<ProjectSummary>(items, next, connection.TotalCount);
    }

    /// <inheritdoc />
    public async Task<ProjectDetail?> GetProjectAsync(string projectId, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(projectId);

        var data = await _client
            .QueryAsync<NodeData<ProjectDetailNode>>(
                ProjectQuery,
                new Dictionary<string, object?> { ["projectId"] = projectId },
                ct)
            .ConfigureAwait(false);

        var project = data.Node;

        if (project is null || string.IsNullOrEmpty(project.Id))
        {
            // No project under that id this account can see: the screen says so instead of showing an
            // empty project.
            return null;
        }

        var fieldNames = new List<string>();

        foreach (var field in project.Fields?.Nodes ?? new List<FieldNode>())
        {
            if (!string.IsNullOrWhiteSpace(field.Name))
            {
                fieldNames.Add(field.Name!);
            }
        }

        return new ProjectDetail(
            project.Id!,
            project.Number,
            project.Title ?? string.Empty,
            project.Closed ? ProjectState.Closed : ProjectState.Open,
            project.Public,
            project.ShortDescription,
            project.Url ?? string.Empty,
            project.Items?.TotalCount ?? 0,
            project.ViewerCanUpdate,
            fieldNames);
    }

    /// <inheritdoc />
    public async Task<PagedResult<ProjectItem>> GetItemsAsync(
        string projectId,
        PagedRequest request,
        CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(projectId);
        ArgumentNullException.ThrowIfNull(request);

        var variables = new Dictionary<string, object?>
        {
            ["projectId"] = projectId,
            ["first"] = Math.Clamp(request.PageSize, 1, MaxPageSize),
            ["after"] = request.Cursor,
        };

        var data = await _client
            .QueryAsync<NodeData<ProjectItemsNode>>(ItemsQuery, variables, ct)
            .ConfigureAwait(false);

        var connection = data.Node?.Items;

        if (connection is null)
        {
            return PagedResult<ProjectItem>.Empty;
        }

        var items = new List<ProjectItem>();

        foreach (var node in connection.Nodes ?? new List<ItemNode>())
        {
            if (string.IsNullOrEmpty(node.Id))
            {
                continue;
            }

            items.Add(new ProjectItem(
                node.Id!,
                KindOf(node.Type, node.Content),
                node.Content?.Number,
                node.Content?.Title ?? string.Empty,
                node.Content?.State,
                node.IsArchived,
                node.UpdatedAt,
                Fields(node.FieldValues?.Nodes)));
        }

        var next = connection.PageInfo is { HasNextPage: true } ? connection.PageInfo.EndCursor : null;

        return new PagedResult<ProjectItem>(items, next, connection.TotalCount);
    }

    /// <summary>
    /// The four field value shapes this build reads, in the order GitHub returned them. A value whose field
    /// has no name, or whose text is empty, is left out: a field nobody can name is not a fact.
    /// </summary>
    private static List<ProjectFieldValue> Fields(List<FieldValueNode>? nodes)
    {
        var fields = new List<ProjectFieldValue>();

        foreach (var node in nodes ?? new List<FieldValueNode>())
        {
            var name = node.Field?.Name;

            if (string.IsNullOrWhiteSpace(name))
            {
                continue;
            }

            string? value = null;

            if (!string.IsNullOrEmpty(node.Text))
            {
                value = node.Text;
            }
            else if (node.Number is { } number)
            {
                value = NumberText.Format((decimal)number);
            }
            else if (!string.IsNullOrEmpty(node.Date))
            {
                value = DateValue(node.Date!);
            }
            else if (!string.IsNullOrEmpty(node.Name))
            {
                value = node.Name;
            }

            if (!string.IsNullOrWhiteSpace(value))
            {
                fields.Add(new ProjectFieldValue(name!, value!));
            }
        }

        return fields;
    }

    /// <summary>
    /// A project date field arrives as GitHub's own date scalar, an ISO date with no time in it. It is
    /// shown in the app's date wording when it parses, and exactly as GitHub sent it when it does not.
    /// </summary>
    private static string DateValue(string date)
    {
        if (DateTimeOffset.TryParse(
                date,
                CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
                out var parsed))
        {
            return DateText.FormatDate(parsed);
        }

        return date;
    }

    private static ProjectItemKind KindOf(string? type, ContentNode? content) => type switch
    {
        "ISSUE" => ProjectItemKind.Issue,
        "PULL_REQUEST" => ProjectItemKind.PullRequest,
        "DRAFT_ISSUE" => ProjectItemKind.DraftIssue,
        "REDACTED" => ProjectItemKind.Redacted,
        _ => content switch
        {
            { State: { Length: > 0 } } => ProjectItemKind.Issue,
            { Number: not null } => ProjectItemKind.Issue,
            { Title: { Length: > 0 } } => ProjectItemKind.DraftIssue,
            _ => ProjectItemKind.Unknown,
        },
    };

    /// <summary>
    /// data.repository, for the project list. The one envelope shape serves both queries whose payload is
    /// the connection under the repository.
    /// </summary>
    internal sealed class ProjectsData
    {
        public ProjectsRepository? Repository { get; set; }
    }

    /// <summary>data.repository, with the project connection.</summary>
    internal sealed class ProjectsRepository
    {
        public ProjectConnection? ProjectsV2 { get; set; }
    }

    /// <summary>Repository.projectsV2.</summary>
    internal sealed class ProjectConnection
    {
        public int TotalCount { get; set; }

        public PageInfoNode? PageInfo { get; set; }

        public List<ProjectNode>? Nodes { get; set; }
    }

    /// <summary>One project as the list reads it.</summary>
    internal sealed class ProjectNode
    {
        public string? Id { get; set; }

        public int Number { get; set; }

        public string? Title { get; set; }

        public bool Closed { get; set; }

        public bool Public { get; set; }

        public DateTimeOffset UpdatedAt { get; set; }

        public string? Url { get; set; }

        public ItemsCount? Items { get; set; }
    }

    /// <summary>A connection read only for its count: the items of a project in the list.</summary>
    internal sealed class ItemsCount
    {
        public int TotalCount { get; set; }
    }

    /// <summary>One page cursor pair.</summary>
    internal sealed class PageInfoNode
    {
        public bool HasNextPage { get; set; }

        public string? EndCursor { get; set; }
    }

    /// <summary>data.node, for a query addressed by node id. The inline fragments fill in the one shape asked for.</summary>
    internal sealed class NodeData<T>
        where T : class
    {
        public T? Node { get; set; }
    }

    /// <summary>One project with the facts its screen shows above the items.</summary>
    internal sealed class ProjectDetailNode
    {
        public string? Id { get; set; }

        public int Number { get; set; }

        public string? Title { get; set; }

        public bool Closed { get; set; }

        public bool Public { get; set; }

        public string? ShortDescription { get; set; }

        public string? Url { get; set; }

        public bool ViewerCanUpdate { get; set; }

        public ItemsCount? Items { get; set; }

        public FieldsConnection? Fields { get; set; }
    }

    /// <summary>ProjectV2.fields, read only for the names.</summary>
    internal sealed class FieldsConnection
    {
        public List<FieldNode>? Nodes { get; set; }
    }

    /// <summary>One project field, through the common interface that carries its name.</summary>
    internal sealed class FieldNode
    {
        public string? Name { get; set; }
    }

    /// <summary>data.node, for the items query.</summary>
    internal sealed class ProjectItemsNode
    {
        public ItemConnection? Items { get; set; }
    }

    /// <summary>ProjectV2.items.</summary>
    internal sealed class ItemConnection
    {
        public int TotalCount { get; set; }

        public PageInfoNode? PageInfo { get; set; }

        public List<ItemNode>? Nodes { get; set; }
    }

    /// <summary>One project item, with its content and its field values.</summary>
    internal sealed class ItemNode
    {
        public string? Id { get; set; }

        public string? Type { get; set; }

        public bool IsArchived { get; set; }

        public DateTimeOffset UpdatedAt { get; set; }

        public ContentNode? Content { get; set; }

        public FieldValuesConnection? FieldValues { get; set; }
    }

    /// <summary>
    /// The content of an item, flattened: an issue and a pull request both report a number, a title and a
    /// state, and a draft issue reports a title and nothing else. The three fragments land in one object
    /// because the query selects only these members from each.
    /// </summary>
    internal sealed class ContentNode
    {
        public int? Number { get; set; }

        public string? Title { get; set; }

        public string? State { get; set; }
    }

    /// <summary>ProjectV2Item.fieldValues.</summary>
    internal sealed class FieldValuesConnection
    {
        public List<FieldValueNode>? Nodes { get; set; }
    }

    /// <summary>
    /// One field value, flattened over the four shapes the query asks for. Exactly one of text, number,
    /// date and name is set on a real value; the rest stay null.
    /// </summary>
    internal sealed class FieldValueNode
    {
        public string? Text { get; set; }

        public double? Number { get; set; }

        public string? Date { get; set; }

        public string? Name { get; set; }

        public FieldNode? Field { get; set; }
    }
}
