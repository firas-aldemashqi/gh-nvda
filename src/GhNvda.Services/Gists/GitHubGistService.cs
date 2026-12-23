using System.Globalization;
using System.Net.Http;
using System.Text.Json.Serialization;
using GhNvda.Contracts.Abstractions;
using GhNvda.Contracts.Models;

namespace GhNvda.Services.Gists;

/// <summary>
/// Gists over REST, which is where GitHub documents them in full:
///   GET  /gists                 the authenticated account's gists
///   GET  /gists/{gist_id}       one gist with its files
///   POST /gists                 create one
///   PATCH /gists/{gist_id}      change its description or a file's text
/// https://docs.github.com/en/rest/gists/gists
///
/// Three facts from that page shape this file:
///   the list reports each file's name, size and address but not its content, so a row counts files and
///   never claims to hold text it did not read;
///   a file's content may come back truncated at one megabyte, and the reply says so per file, which is
///   carried to the screen instead of being shown as the whole file;
///   a PATCH that names one file changes that file and nothing else, so the edit body is built from what
///   the caller actually asked to change.
///
/// Paging is by page number, which is what this endpoint takes. The list reports no total, so the next page
/// is offered only while a page came back full, and the count of rows is the count the app loaded rather
/// than a number GitHub never sent.
/// </summary>
public sealed class GitHubGistService : IGistService
{
    /// <summary>The largest page this endpoint serves.</summary>
    private const int MaxPageSize = 100;

    private readonly IGitHubClient _client;

    /// <summary>Creates the service over the one API client.</summary>
    public GitHubGistService(IGitHubClient client)
    {
        _client = client;
    }

    /// <inheritdoc />
    public async Task<PagedResult<GistSummary>> GetGistsAsync(PagedRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);

        var pageSize = Math.Clamp(request.PageSize, 1, MaxPageSize);
        var page = PageOf(request.Cursor);

        var query = new Dictionary<string, string?>
        {
            ["per_page"] = pageSize.ToString(CultureInfo.InvariantCulture),
            ["page"] = page.ToString(CultureInfo.InvariantCulture),
        };

        var rows = await _client
            .GetAsync<List<GistPayload>>("gists", query, ct)
            .ConfigureAwait(false);

        var items = new List<GistSummary>();

        foreach (var row in rows)
        {
            if (string.IsNullOrEmpty(row.Id))
            {
                continue;
            }

            items.Add(new GistSummary(
                row.Id!,
                row.Description ?? string.Empty,
                row.Public,
                row.Files?.Count ?? 0,
                row.Owner?.Login ?? string.Empty,
                row.CreatedAt,
                row.UpdatedAt,
                row.HtmlUrl ?? string.Empty));
        }

        // A page that came back full may have a page after it; a page that came back short is the last one.
        // GitHub reports no total here, so the count stays at zero and the screen reports what it loaded.
        var next = items.Count >= pageSize
            ? (page + 1).ToString(CultureInfo.InvariantCulture)
            : null;

        return new PagedResult<GistSummary>(items, next, 0);
    }

    /// <inheritdoc />
    public async Task<GistDetail> GetGistAsync(string gistId, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(gistId);

        var gist = await _client
            .GetAsync<GistPayload>(GistPath(gistId), null, ct)
            .ConfigureAwait(false);

        return ToDetail(gist);
    }

    /// <inheritdoc />
    public async Task<GistDetail> CreateGistAsync(GistDraft draft, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(draft);

        if (draft.IsMissingFileName || draft.IsMissingContent)
        {
            throw new GitHubException(GitHubError.Create(
                GitHubErrorKind.Validation,
                GistOperations.Create,
                "A gist needs one named file with content, and GitHub requires one."));
        }

        var payload = new CreateGistPayload
        {
            Description = string.IsNullOrWhiteSpace(draft.Description) ? null : draft.Description,
            Public = draft.Public,
            Files = new Dictionary<string, GistFilePayload>(StringComparer.Ordinal)
            {
                [draft.FileName.Trim()] = new GistFilePayload { Content = draft.Content },
            },
        };

        var created = await _client
            .SendAsync<GistPayload>(HttpMethod.Post, "gists", payload, ct)
            .ConfigureAwait(false);

        if (created is null || string.IsNullOrEmpty(created.Id))
        {
            throw new GitHubException(GitHubError.Create(
                GitHubErrorKind.Unknown,
                GistOperations.Create,
                "GitHub accepted the request without returning the gist it created."));
        }

        return ToDetail(created);
    }

    /// <inheritdoc />
    public async Task<GistDetail> UpdateGistAsync(GistEdit edit, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(edit);
        ArgumentException.ThrowIfNullOrWhiteSpace(edit.GistId);

        if (edit.IsEmpty)
        {
            throw new GitHubException(GitHubError.Create(
                GitHubErrorKind.Validation,
                GistOperations.Update,
                "The edit names neither a description nor a file, so there is nothing to send."));
        }

        if (edit.IsMissingContent)
        {
            throw new GitHubException(GitHubError.Create(
                GitHubErrorKind.Validation,
                GistOperations.Update,
                "A file was named with no content, and an empty file is not an edit this app sends."));
        }

        var payload = new UpdateGistPayload
        {
            Description = edit.Description,
            Files = edit.FileName is { Length: > 0 } fileName
                ? new Dictionary<string, GistFilePayload>(StringComparer.Ordinal)
                {
                    [fileName] = new GistFilePayload { Content = edit.Content ?? string.Empty },
                }
                : null,
        };

        var updated = await _client
            .SendAsync<GistPayload>(HttpMethod.Patch, GistPath(edit.GistId), payload, ct)
            .ConfigureAwait(false);

        if (updated is null || string.IsNullOrEmpty(updated.Id))
        {
            throw new GitHubException(GitHubError.Create(
                GitHubErrorKind.Unknown,
                GistOperations.Update,
                "GitHub accepted the request without returning the gist it changed."));
        }

        return ToDetail(updated);
    }

    /// <summary>
    /// One gist's reply as the app reads it. The files arrive as an object keyed by file name, so the name
    /// comes from the key and the payload is read for its content, its size and its truncated flag.
    /// </summary>
    private static GistDetail ToDetail(GistPayload payload)
    {
        var files = new List<GistFile>();

        foreach (var pair in payload.Files ?? new Dictionary<string, GistFilePayload>(StringComparer.Ordinal))
        {
            var name = pair.Value?.Filename is { Length: > 0 } reported ? reported : pair.Key;

            files.Add(new GistFile(
                name,
                pair.Value?.Content ?? string.Empty,
                pair.Value?.Truncated ?? false,
                pair.Value?.Size ?? 0,
                pair.Value?.Language,
                pair.Value?.RawUrl));
        }

        return new GistDetail(
            payload.Id ?? string.Empty,
            payload.Description ?? string.Empty,
            payload.Public,
            payload.Owner?.Login ?? string.Empty,
            payload.CreatedAt,
            payload.UpdatedAt,
            payload.Comments,
            payload.HtmlUrl ?? string.Empty,
            files);
    }

    /// <summary>The one address these calls use, with the id escaped so it cannot change the path.</summary>
    private static string GistPath(string gistId) => "gists/" + Uri.EscapeDataString(gistId);

    /// <summary>The page number a cursor holds, defaulting to the first page.</summary>
    private static int PageOf(string? cursor) =>
        cursor is { Length: > 0 } && int.TryParse(cursor, NumberStyles.Integer, CultureInfo.InvariantCulture, out var page) && page > 0
            ? page
            : 1;

    /// <summary>
    /// One gist as both the list and the one-gist endpoint return it. The names are lower case because they
    /// are the wire format GitHub documents, not this app's naming.
    /// </summary>
    internal sealed class GistPayload
    {
        public string? Id { get; set; }

        public string? Description { get; set; }

        [JsonPropertyName("public")]
        public bool Public { get; set; }

        public string? HtmlUrl { get; set; }

        public DateTimeOffset CreatedAt { get; set; }

        public DateTimeOffset UpdatedAt { get; set; }

        public int Comments { get; set; }

        public GistOwner? Owner { get; set; }

        public Dictionary<string, GistFilePayload>? Files { get; set; }
    }

    /// <summary>The account a gist belongs to, read only for its login.</summary>
    internal sealed class GistOwner
    {
        public string? Login { get; set; }
    }

    /// <summary>
    /// One file of a gist: its name, its text, whether the text is complete, and its address. The names are
    /// spelled out because this type is used in both directions: read, and written as the body of a create or
    /// an update. Without them a write would send "Content" where GitHub reads "content", and a read would
    /// leave the raw address empty because "raw_url" is not "RawUrl" in any casing.
    /// </summary>
    internal sealed class GistFilePayload
    {
        [JsonPropertyName("filename")]
        public string? Filename { get; set; }

        [JsonPropertyName("content")]
        public string? Content { get; set; }

        [JsonPropertyName("truncated")]
        public bool? Truncated { get; set; }

        [JsonPropertyName("size")]
        public int? Size { get; set; }

        [JsonPropertyName("language")]
        public string? Language { get; set; }

        [JsonPropertyName("raw_url")]
        public string? RawUrl { get; set; }
    }

    /// <summary>
    /// The body of POST /gists. A null description is left out entirely, which is what makes GitHub create
    /// the gist with none instead of with an empty one.
    /// https://docs.github.com/en/rest/gists/gists#create-a-gist
    /// </summary>
    internal sealed class CreateGistPayload
    {
        [JsonPropertyName("description")]
        public string? Description { get; set; }

        [JsonPropertyName("public")]
        public bool Public { get; set; }

        [JsonPropertyName("files")]
        public Dictionary<string, GistFilePayload>? Files { get; set; }
    }

    /// <summary>
    /// The body of PATCH /gists/{gist_id}: only what the caller asked to change. A null description is left
    /// out, so a file edit cannot clear a description by accident.
    /// https://docs.github.com/en/rest/gists/gists#update-a-gist
    /// </summary>
    internal sealed class UpdateGistPayload
    {
        [JsonPropertyName("description")]
        public string? Description { get; set; }

        [JsonPropertyName("files")]
        public Dictionary<string, GistFilePayload>? Files { get; set; }
    }
}
