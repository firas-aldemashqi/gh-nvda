using System.Net.Http;
using System.Text.Json.Serialization;
using GhNvda.Contracts.Abstractions;
using GhNvda.Contracts.Formatting;
using GhNvda.Contracts.Models;

namespace GhNvda.Services.Organizations;

/// <summary>
/// Organizations through GitHub's REST endpoints. Every address and field below is quoted from GitHub's
/// own page for it, and each list pages by number, which is what these three endpoints do.
///
/// https://docs.github.com/en/rest/orgs/orgs
///   GET /user/orgs          the organizations the account belongs to; per_page is capped at 100
///   GET /orgs/{org}         one organization: its name, description, blog, location and counts
///   GET /orgs/{org}/repos   an organization's repositories, one page at a time
///
/// https://docs.github.com/en/rest/repos/repos#list-organization-repositories
///   GET /orgs/{org}/repos?type=all&amp;per_page&amp;page
/// </summary>
public sealed class GitHubOrganizationService : IOrganizationService
{
    /// <summary>The documented ceiling for these endpoints: "per_page", maximum 100.</summary>
    private const int MaxPageSize = 100;

    private readonly IGitHubClient _client;

    /// <summary>Creates the service over the one API client.</summary>
    public GitHubOrganizationService(IGitHubClient client)
    {
        _client = client;
    }

    /// <inheritdoc />
    public async Task<PagedResult<OrganizationSummary>> GetOrganizationsAsync(PagedRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);

        var pageSize = Math.Clamp(request.PageSize, 1, MaxPageSize);
        var page = PageNumber(request.Cursor);

        var parameters = new Dictionary<string, string?>
        {
            ["per_page"] = NumberText.Format(pageSize),
            ["page"] = NumberText.Format(page),
        };

        var rows = await _client.GetAsync<List<OrganizationPayload>>("user/orgs", parameters, ct).ConfigureAwait(false);
        var received = rows?.Count ?? 0;
        var items = new List<OrganizationSummary>();

        foreach (var row in rows ?? new List<OrganizationPayload>())
        {
            if (string.IsNullOrWhiteSpace(row.Login))
            {
                continue;
            }

            items.Add(new OrganizationSummary(row.Id, row.Login!, row.Description));
        }

        var next = received == pageSize ? NumberText.Format(page + 1) : null;

        return new PagedResult<OrganizationSummary>(items, next, 0);
    }

    /// <inheritdoc />
    public async Task<OrganizationDetail?> GetOrganizationAsync(string login, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(login);

        var row = await _client
            .GetAsync<OrganizationPayload>("orgs/" + Uri.EscapeDataString(login), query: null, ct: ct)
            .ConfigureAwait(false);

        if (row is null || string.IsNullOrWhiteSpace(row.Login))
        {
            return null;
        }

        return new OrganizationDetail(
            row.Login!,
            row.Name,
            row.Description,
            row.Blog,
            row.Location,
            row.PublicRepos,
            row.PublicMembers,
            row.CreatedAt,
            row.IsVerified);
    }

    /// <inheritdoc />
    public async Task<PagedResult<RepositorySummary>> GetRepositoriesAsync(string login, PagedRequest request, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(login);
        ArgumentNullException.ThrowIfNull(request);

        var pageSize = Math.Clamp(request.PageSize, 1, MaxPageSize);
        var page = PageNumber(request.Cursor);

        var parameters = new Dictionary<string, string?>
        {
            ["type"] = "all",
            ["per_page"] = NumberText.Format(pageSize),
            ["page"] = NumberText.Format(page),
        };

        var rows = await _client
            .GetAsync<List<OrganizationRepositoryPayload>>("orgs/" + Uri.EscapeDataString(login) + "/repos", parameters, ct)
            .ConfigureAwait(false);

        var received = rows?.Count ?? 0;
        var items = new List<RepositorySummary>();

        foreach (var row in rows ?? new List<OrganizationRepositoryPayload>())
        {
            if (string.IsNullOrWhiteSpace(row.Name))
            {
                continue;
            }

            items.Add(new RepositorySummary(
                row.Id,
                row.Owner?.Login ?? login,
                row.Name!,
                row.Description,
                row.Private,
                string.IsNullOrWhiteSpace(row.DefaultBranch) ? "main" : row.DefaultBranch!,
                row.Language,
                row.StargazersCount,
                row.UpdatedAt));
        }

        var next = received == pageSize ? NumberText.Format(page + 1) : null;

        return new PagedResult<RepositorySummary>(items, next, 0);
    }

    private static int PageNumber(string? cursor)
    {
        if (string.IsNullOrEmpty(cursor))
        {
            return 1;
        }

        return int.TryParse(cursor, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var page) && page > 0
            ? page
            : 1;
    }

    /// <summary>
    /// One organization, as both organization endpoints send it. Only the members this app reads are
    /// declared; a member GitHub leaves out of a reply keeps its default, and the screen then says the
    /// value is unknown rather than showing a zero as if it were a fact.
    /// </summary>
    internal sealed class OrganizationPayload
    {
        [JsonPropertyName("id")]
        public long Id { get; set; }

        [JsonPropertyName("login")]
        public string? Login { get; set; }

        [JsonPropertyName("name")]
        public string? Name { get; set; }

        [JsonPropertyName("description")]
        public string? Description { get; set; }

        [JsonPropertyName("blog")]
        public string? Blog { get; set; }

        [JsonPropertyName("location")]
        public string? Location { get; set; }

        [JsonPropertyName("is_verified")]
        public bool IsVerified { get; set; }

        [JsonPropertyName("public_repos")]
        public int PublicRepos { get; set; }

        [JsonPropertyName("public_members")]
        public int PublicMembers { get; set; }

        [JsonPropertyName("created_at")]
        public DateTimeOffset CreatedAt { get; set; }
    }

    /// <summary>
    /// One repository in an organization's list, as <c>GET /orgs/{org}/repos</c> sends it. The names are
    /// the wire names GitHub documents, not this app's naming.
    /// </summary>
    internal sealed class OrganizationRepositoryPayload
    {
        [JsonPropertyName("id")]
        public long Id { get; set; }

        [JsonPropertyName("name")]
        public string? Name { get; set; }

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

        [JsonPropertyName("owner")]
        public OwnerPayload? Owner { get; set; }
    }

    /// <summary>The owner of a repository row, read only for the login.</summary>
    internal sealed class OwnerPayload
    {
        [JsonPropertyName("login")]
        public string? Login { get; set; }
    }
}
