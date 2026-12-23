using System.Text.Json.Serialization;
using GhNvda.Contracts.Abstractions;
using GhNvda.Contracts.Models;

namespace GhNvda.Services.Repositories;

/// <summary>
/// Creating a repository, forking one, changing its settings and managing its collaborators, through the
/// REST endpoints GitHub documents for each. GraphQL would read these facts perfectly well, but the
/// writes are REST, and one shape per operation is one thing to keep correct.
///
///   POST   /user/repos                                        create in the signed-in account
///   POST   /repos/{owner}/{repo}/forks                        fork into the signed-in account
///   PATCH  /repos/{owner}/{repo}                              description and visibility
///   GET    /repos/{owner}/{repo}/topics                       read the topics
///   PUT    /repos/{owner}/{repo}/topics                       replace the whole topic list
///   GET    /repos/{owner}/{repo}/collaborators                who has access, and how much
///   PUT    /repos/{owner}/{repo}/collaborators/{username}     add, or change the permission of, one
///   DELETE /repos/{owner}/{repo}/collaborators/{username}     remove one
///
/// https://docs.github.com/en/rest/repos/repos#create-a-repository-for-the-authenticated-user
/// https://docs.github.com/en/rest/repos/forks#create-a-fork
/// https://docs.github.com/en/rest/repos/repos#update-a-repository
/// https://docs.github.com/en/rest/repos/repos#get-all-repository-topics
/// https://docs.github.com/en/rest/repos/repos#replace-all-repository-topics
/// https://docs.github.com/en/rest/collaborators/collaborators#list-repository-collaborators
/// https://docs.github.com/en/rest/collaborators/collaborators#add-a-repository-collaborator
/// https://docs.github.com/en/rest/collaborators/collaborators#remove-a-repository-collaborator
///
/// Every call goes through the one API client, so no write is retried and every failure arrives
/// classified.
/// </summary>
public sealed class GitHubRepositoryWriteService : IRepositoryWriteService
{
    /// <summary>GitHub's ceiling for one page of collaborators.</summary>
    private const int MaxPageSize = 100;

    private readonly IGitHubClient _client;

    /// <summary>Creates the service over the one API client.</summary>
    public GitHubRepositoryWriteService(IGitHubClient client)
    {
        ArgumentNullException.ThrowIfNull(client);
        _client = client;
    }

    /// <inheritdoc />
    public async Task<RepositorySummary> CreateAsync(NewRepositoryDraft draft, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(draft);
        ArgumentException.ThrowIfNullOrWhiteSpace(draft.Name);

        var payload = new CreateRepositoryPayload
        {
            Name = draft.Name.Trim(),
            Description = string.IsNullOrWhiteSpace(draft.Description) ? null : draft.Description,
            Private = draft.IsPrivate,
        };

        var reply = await _client
            .SendAsync<RepositoryReply>(HttpMethod.Post, "user/repos", payload, ct)
            .ConfigureAwait(false);

        return reply.ToSummary();
    }

    /// <inheritdoc />
    public async Task<RepositorySummary> ForkAsync(string owner, string name, string? forkName, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(owner);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        // An empty body is what a plain fork sends; the name is only there when the reader chose a
        // different one, because GitHub reuses the source name when it is absent.
        var payload = string.IsNullOrWhiteSpace(forkName)
            ? null
            : new ForkRepositoryPayload { Name = forkName!.Trim() };

        var reply = await _client
            .SendAsync<RepositoryReply>(HttpMethod.Post, RepositoryPath(owner, name) + "/forks", payload, ct)
            .ConfigureAwait(false);

        return reply.ToSummary();
    }

    /// <inheritdoc />
    public async Task<RepositorySummary> UpdateSettingsAsync(
        string owner,
        string name,
        RepositorySettingsChange change,
        CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(owner);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(change);

        // `private` is the documented switch for both directions; `visibility` exists too, and sending
        // both invites a reply that disagrees with itself on an organization that restricts one of them.
        var payload = new UpdateRepositoryPayload
        {
            Description = change.Description ?? string.Empty,
            Private = change.IsPrivate,
        };

        var reply = await _client
            .SendAsync<RepositoryReply>(HttpMethod.Patch, RepositoryPath(owner, name), payload, ct)
            .ConfigureAwait(false);

        // The topics call replaces the whole list, so it is sent with the list the reader is looking at,
        // empty included: an empty list is how every topic is removed.
        var topics = new TopicsPayload { Names = change.Topics ?? Array.Empty<string>() };
        _ = await _client
            .SendAsync<TopicsReply>(HttpMethod.Put, RepositoryPath(owner, name) + "/topics", topics, ct)
            .ConfigureAwait(false);

        return reply.ToSummary();
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<string>> GetTopicsAsync(string owner, string name, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(owner);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        var reply = await _client
            .GetAsync<TopicsReply>(RepositoryPath(owner, name) + "/topics", null, ct)
            .ConfigureAwait(false);

        return reply.Names ?? (IReadOnlyList<string>)Array.Empty<string>();
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<CollaboratorInfo>> GetCollaboratorsAsync(string owner, string name, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(owner);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        var query = new Dictionary<string, string?>
        {
            ["affiliation"] = "all",
            ["per_page"] = MaxPageSize.ToString(System.Globalization.CultureInfo.InvariantCulture),
        };

        var reply = await _client
            .GetAsync<List<CollaboratorReply>>(RepositoryPath(owner, name) + "/collaborators", query, ct)
            .ConfigureAwait(false);

        var collaborators = new List<CollaboratorInfo>();

        foreach (var collaborator in reply ?? new List<CollaboratorReply>())
        {
            if (string.IsNullOrWhiteSpace(collaborator.Login))
            {
                continue;
            }

            var permission = RepositoryPermissions.FromRole(collaborator.RoleName);

            if (permission.Length == 0)
            {
                permission = FromPermissions(collaborator.Permissions);
            }

            collaborators.Add(new CollaboratorInfo(collaborator.Login!, permission));
        }

        return collaborators;
    }

    /// <inheritdoc />
    public async Task SetCollaboratorAsync(string owner, string name, string login, string permission, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(owner);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(login);

        var value = RepositoryPermissions.IsKnown(permission) ? permission : RepositoryPermissions.Push;
        var payload = new CollaboratorPayload { Permission = value };

        // 201 means an invitation was created and 204 means the access was set at once; neither carries
        // anything the screen needs, because the list is re-read afterwards.
        _ = await _client
            .SendAsync<object>(HttpMethod.Put, CollaboratorPath(owner, name, login), payload, ct)
            .ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task RemoveCollaboratorAsync(string owner, string name, string login, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(owner);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(login);

        _ = await _client
            .SendAsync<object>(HttpMethod.Delete, CollaboratorPath(owner, name, login), null, ct)
            .ConfigureAwait(false);
    }

    /// <summary>
    /// The permission from the flag set, for a reply that carries no role name. The strongest true flag
    /// wins, which is what the flags mean: admin implies the rest.
    /// </summary>
    private static string FromPermissions(CollaboratorPermissionsReply? permissions)
    {
        if (permissions is null)
        {
            return string.Empty;
        }

        if (permissions.Admin)
        {
            return RepositoryPermissions.Admin;
        }

        if (permissions.Maintain)
        {
            return RepositoryPermissions.Maintain;
        }

        if (permissions.Push)
        {
            return RepositoryPermissions.Push;
        }

        if (permissions.Triage)
        {
            return RepositoryPermissions.Triage;
        }

        return permissions.Pull ? RepositoryPermissions.Pull : string.Empty;
    }

    private static string RepositoryPath(string owner, string name) =>
        "repos/" + Uri.EscapeDataString(owner) + "/" + Uri.EscapeDataString(name);

    private static string CollaboratorPath(string owner, string name, string login) =>
        RepositoryPath(owner, name) + "/collaborators/" + Uri.EscapeDataString(login);

    /// <summary>The body the create endpoint takes. Only the three facts the form asks for are sent.</summary>
    internal sealed class CreateRepositoryPayload
    {
        [JsonPropertyName("name")]
        public string Name { get; set; } = string.Empty;

        [JsonPropertyName("description")]
        public string? Description { get; set; }

        [JsonPropertyName("private")]
        public bool Private { get; set; }
    }

    /// <summary>The body the fork endpoint takes when the reader chose a different name.</summary>
    internal sealed class ForkRepositoryPayload
    {
        [JsonPropertyName("name")]
        public string? Name { get; set; }
    }

    /// <summary>The body the update endpoint takes.</summary>
    internal sealed class UpdateRepositoryPayload
    {
        [JsonPropertyName("description")]
        public string Description { get; set; } = string.Empty;

        [JsonPropertyName("private")]
        public bool Private { get; set; }
    }

    /// <summary>The body the topics endpoint takes: the whole list, replacing what is there.</summary>
    internal sealed class TopicsPayload
    {
        [JsonPropertyName("names")]
        public IReadOnlyList<string> Names { get; set; } = Array.Empty<string>();
    }

    /// <summary>What the topics endpoint answers with, on a read and on a write.</summary>
    internal sealed class TopicsReply
    {
        [JsonPropertyName("names")]
        public List<string>? Names { get; set; }
    }

    /// <summary>The body the add-collaborator endpoint takes.</summary>
    internal sealed class CollaboratorPayload
    {
        [JsonPropertyName("permission")]
        public string Permission { get; set; } = RepositoryPermissions.Push;
    }
}

/// <summary>
/// One repository as the REST endpoints answer it, mapped to the row the list already shows. The REST
/// shape carries the same facts as the GraphQL node under different names, and both end up in one
/// <see cref="RepositorySummary"/> so a repository created or forked here reads like any other row.
/// </summary>
internal sealed class RepositoryReply
{
    [JsonPropertyName("id")]
    public long Id { get; set; }

    [JsonPropertyName("name")]
    public string? Name { get; set; }

    [JsonPropertyName("owner")]
    public RepositoryOwnerReply? Owner { get; set; }

    [JsonPropertyName("description")]
    public string? Description { get; set; }

    [JsonPropertyName("private")]
    public bool Private { get; set; }

    [JsonPropertyName("default_branch")]
    public string? DefaultBranch { get; set; }

    [JsonPropertyName("language")]
    public string? Language { get; set; }

    [JsonPropertyName("stargazers_count")]
    public int StargazersCount { get; set; }

    [JsonPropertyName("updated_at")]
    public DateTimeOffset UpdatedAt { get; set; }

    /// <summary>Maps the reply to the summary every repository list reads.</summary>
    public RepositorySummary ToSummary() =>
        new(
            Id,
            Owner?.Login ?? string.Empty,
            Name ?? string.Empty,
            Description,
            Private,
            // A repository created without a commit has no default branch yet, and GitHub answers null.
            DefaultBranch ?? string.Empty,
            Language,
            StargazersCount,
            UpdatedAt);
}

/// <summary>Repository.owner, read only for the login.</summary>
internal sealed class RepositoryOwnerReply
{
    [JsonPropertyName("login")]
    public string? Login { get; set; }
}

/// <summary>
/// One collaborator as the list endpoint answers it. <c>role_name</c> is the name GitHub gives the
/// access; <c>permissions</c> is the older set of flags, kept as the fallback for a reply without a role.
/// </summary>
internal sealed class CollaboratorReply
{
    [JsonPropertyName("login")]
    public string? Login { get; set; }

    [JsonPropertyName("role_name")]
    public string? RoleName { get; set; }

    [JsonPropertyName("permissions")]
    public CollaboratorPermissionsReply? Permissions { get; set; }
}

/// <summary>The permission flags a collaborator reply can carry.</summary>
internal sealed class CollaboratorPermissionsReply
{
    [JsonPropertyName("admin")]
    public bool Admin { get; set; }

    [JsonPropertyName("maintain")]
    public bool Maintain { get; set; }

    [JsonPropertyName("push")]
    public bool Push { get; set; }

    [JsonPropertyName("triage")]
    public bool Triage { get; set; }

    [JsonPropertyName("pull")]
    public bool Pull { get; set; }
}
