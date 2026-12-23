using System.Net.Http;
using System.Text;
using System.Text.Json.Serialization;
using GhNvda.Contracts.Abstractions;

namespace GhNvda.Services.Code;

/// <summary>
/// Writing one file back to one branch, through the two endpoints GitHub documents for it.
///
/// The read is GraphQL, the same Blob shape the read-only file screen uses, plus <c>oid</c>: the blob's
/// object id is what GitHub's contents endpoint compares against, and a write whose <c>sha</c> is stale
/// is refused instead of overwriting a change somebody else made meanwhile.
/// https://docs.github.com/en/graphql/reference/objects#blob
///
/// The write is REST <c>PUT /repos/{owner}/{repo}/contents/{path}</c>, which creates the commit and
/// moves the branch in one request: on GitHub a commit to a branch is the push, so there is no second
/// call to make and nothing that can be half done.
/// https://docs.github.com/en/rest/repos/contents#create-or-update-file-contents
///
/// What it will not do:
///   it never reads, holds or sends the access token itself. The one transport attaches it, so no value
///   that passes through this class can carry a credential into a request body or a file;
///   it never sends a text larger than <see cref="MaxEditableBytes"/>, which is the same limit the
///   reader was shown, so what was reviewed is what is sent;
///   it never commits without the blob hash of the version that was read.
/// </summary>
public sealed partial class GitHubCodeEditService : ICodeEditService
{
    /// <summary>
    /// The largest text this app will send. It is the read-only screen's own limit, so a file can never
    /// be opened for editing and then refused at the commit because it grew past a different number.
    /// </summary>
    public const int MaxEditableBytes = GitHubCodeService.MaxDisplayedBytes;

    /// <summary>
    /// The longest commit message this app accepts. GitHub takes more, but a message past this is a
    /// paragraph pasted by mistake, and the field says so before anything is sent.
    /// </summary>
    public const int MaxMessageLength = 4000;

    private const string OpenQuery = @"
query EditableFile($owner: String!, $name: String!, $expression: String!) {
  repository(owner: $owner, name: $name) {
    object(expression: $expression) {
      __typename
      ... on Blob {
        oid
        byteSize
        isBinary
        isTruncated
        text
      }
    }
  }
}";

    private readonly IGitHubClient _client;

    /// <summary>Creates the service over the one API client, which is the only holder of the session.</summary>
    public GitHubCodeEditService(IGitHubClient client)
    {
        _client = client;
    }

    /// <inheritdoc />
    public async Task<FileDraft?> OpenAsync(string owner, string name, string branch, string path, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(owner);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(branch);
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        var clean = CleanPath(path);

        var variables = new Dictionary<string, object?>
        {
            ["owner"] = owner,
            ["name"] = name,
            ["expression"] = branch + ":" + clean,
        };

        var data = await _client.QueryAsync<OpenData>(OpenQuery, variables, ct).ConfigureAwait(false);
        var blob = data.Repository?.Object;

        if (blob is null
            || string.Equals(blob.Typename, "Tree", StringComparison.Ordinal)
            || string.IsNullOrEmpty(blob.Oid))
        {
            return null;
        }

        var size = blob.ByteSize ?? 0;
        var text = blob.Text ?? string.Empty;

        // An empty file is text: it is editable, and writing its first line is the normal reason to open
        // one. Binary and oversized files are the two states this refuses, with the sentence that says so.
        var state = blob.IsBinary == true
            ? CodeFileState.Binary
            : size > MaxEditableBytes || blob.IsTruncated == true
                ? CodeFileState.TooLarge
                : CodeFileState.Text;

        var shown = state == CodeFileState.Text ? text : string.Empty;

        return new FileDraft(
            owner + "/" + name,
            branch,
            clean,
            blob.Oid!,
            size,
            state,
            state == CodeFileState.Text ? LineDiff.SplitLines(shown).Count : 0,
            shown);
    }

    /// <inheritdoc />
    public async Task<FileCommitResult?> CommitAsync(FileCommitRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.Owner);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.Name);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.Path);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.Branch);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.BlobSha);

        var message = request.Message?.Trim() ?? string.Empty;

        if (message.Length == 0)
        {
            throw new ArgumentException("A commit needs a message.", nameof(request));
        }

        if (message.Length > MaxMessageLength)
        {
            throw new ArgumentException("The commit message is longer than this app sends.", nameof(request));
        }

        var bytes = Encoding.UTF8.GetByteCount(request.Content ?? string.Empty);

        if (bytes > MaxEditableBytes)
        {
            throw new ArgumentException("The text is larger than this app sends.", nameof(request));
        }

        var path = "repos/" + Uri.EscapeDataString(request.Owner)
            + "/" + Uri.EscapeDataString(request.Name)
            + "/contents/" + EscapePath(CleanPath(request.Path));

        var payload = new FileUpdatePayload
        {
            Message = message,
            Content = Convert.ToBase64String(Encoding.UTF8.GetBytes(request.Content ?? string.Empty)),
            Sha = request.BlobSha,
            Branch = request.Branch,
        };

        var reply = await _client
            .SendAsync<FileUpdateResponse>(HttpMethod.Put, path, payload, ct)
            .ConfigureAwait(false);

        if (reply?.Commit?.Sha is not { Length: > 0 } sha)
        {
            return null;
        }

        var when = reply.Commit.Committer?.Date ?? reply.Commit.Author?.Date ?? default;

        return new FileCommitResult(sha, request.Branch, CleanPath(request.Path), message, when);
    }

    /// <summary>A path as GitHub writes it: no leading or trailing slash, no doubled slash.</summary>
    private static string CleanPath(string path)
    {
        var trimmed = path.Replace('\\', '/').Trim();

        while (trimmed.StartsWith('/'))
        {
            trimmed = trimmed[1..];
        }

        while (trimmed.EndsWith('/'))
        {
            trimmed = trimmed[..^1];
        }

        while (trimmed.Contains("//", StringComparison.Ordinal))
        {
            trimmed = trimmed.Replace("//", "/", StringComparison.Ordinal);
        }

        return trimmed;
    }

    /// <summary>
    /// Escapes each segment of a path and keeps the slashes: a repository path is made of segments, and
    /// escaping the whole string would turn its separators into %2F and address the wrong resource.
    /// </summary>
    private static string EscapePath(string path) =>
        string.Join("/", path.Split('/').Select(Uri.EscapeDataString));

    /// <summary>data.repository for the open query.</summary>
    internal sealed class OpenData
    {
        public OpenRepositoryNode? Repository { get; set; }
    }

    /// <summary>data.repository.object, a blob for a file and a tree for a folder.</summary>
    internal sealed class OpenRepositoryNode
    {
        public OpenObjectNode? Object { get; set; }
    }

    /// <summary>The blob fields the editor needs: its hash, its size and its text.</summary>
    internal sealed class OpenObjectNode
    {
        [JsonPropertyName("__typename")]
        public string? Typename { get; set; }

        public string? Oid { get; set; }

        public long? ByteSize { get; set; }

        public bool? IsBinary { get; set; }

        public bool? IsTruncated { get; set; }

        public string? Text { get; set; }
    }

    /// <summary>
    /// The body of the contents write. The names are written out because GitHub reads this shape by its
    /// own field names, and a serializer policy is not a contract.
    /// https://docs.github.com/en/rest/repos/contents#create-or-update-file-contents
    /// </summary>
    internal sealed class FileUpdatePayload
    {
        [JsonPropertyName("message")]
        public string Message { get; set; } = string.Empty;

        [JsonPropertyName("content")]
        public string Content { get; set; } = string.Empty;

        [JsonPropertyName("sha")]
        public string Sha { get; set; } = string.Empty;

        [JsonPropertyName("branch")]
        public string Branch { get; set; } = string.Empty;
    }

    /// <summary>What the contents write answers: the commit it created, when GitHub reports one.</summary>
    internal sealed class FileUpdateResponse
    {
        public FileUpdateCommit? Commit { get; set; }
    }

    /// <summary>The commit inside the write's answer: its hash and the two signatures.</summary>
    internal sealed class FileUpdateCommit
    {
        public string? Sha { get; set; }

        public string? Message { get; set; }

        public FileUpdateSignature? Author { get; set; }

        public FileUpdateSignature? Committer { get; set; }
    }

    /// <summary>A git signature: a name and a date, with no account attached.</summary>
    internal sealed class FileUpdateSignature
    {
        public string? Name { get; set; }

        public DateTimeOffset? Date { get; set; }
    }
}
