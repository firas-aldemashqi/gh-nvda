using System.Text.Json.Serialization;
using GhNvda.Contracts.Abstractions;

namespace GhNvda.Services.Code;

/// <summary>
/// The code surface: a folder and a file through GraphQL, one commit with its changed files through
/// REST.
///
/// Why that split, field by field:
///   the tree is Repository.object(expression: "&lt;branch&gt;:&lt;path&gt;") returning a Tree, whose
///   entries carry a name and a type:
///   https://docs.github.com/en/graphql/reference/objects#tree
///   https://docs.github.com/en/graphql/reference/objects#treeentry
///   the file is the same object resolved to a Blob: byteSize, isBinary, isTruncated and text say both
///   what the file is and whether its text is complete:
///   https://docs.github.com/en/graphql/reference/objects#blob
///   the last commit that touched a path is Commit.history(path:), which is how GitHub itself answers
///   "who changed this file last":
///   https://docs.github.com/en/graphql/reference/objects#commit
///   a commit's changed files and their unified diffs are the REST commit endpoint, because GraphQL
///   reports no hunks at all and the REST `files[].patch` field is the unified diff GitHub itself shows:
///   https://docs.github.com/en/rest/commits/commits#get-a-commit
///
/// What it will not do: show a file it cannot show whole. GitHub truncates a Blob's text past its limit,
/// and a truncated file read as if it were complete is a lie to a screen-reader user, so a file past the
/// app's own limit is reported with its size instead of half its text.
/// </summary>
public sealed class GitHubCodeService : ICodeService
{
    /// <summary>
    /// The largest file the app displays. Past this the screen shows the size and says why, because a
    /// megabyte of text in one read-only field is unusable with a screen reader and slow to build.
    /// </summary>
    public const int MaxDisplayedBytes = 512 * 1024;

    /// <summary>The longest sha GitHub accepts on the commit endpoint; anything else is refused locally.</summary>
    private const int MaxShaLength = 64;

    private const string TreeQuery = @"
query RepositoryTree($owner: String!, $name: String!, $expression: String!) {
  repository(owner: $owner, name: $name) {
    object(expression: $expression) {
      __typename
      ... on Tree {
        entries {
          name
          type
        }
      }
    }
  }
}";

    private const string FileQuery = @"
query RepositoryFile($owner: String!, $name: String!, $expression: String!, $ref: String!, $path: String!) {
  repository(owner: $owner, name: $name) {
    blob: object(expression: $expression) {
      __typename
      ... on Blob {
        byteSize
        isBinary
        isTruncated
        text
      }
    }
    head: object(expression: $ref) {
      ... on Commit {
        history(first: 1, path: $path) {
          nodes {
            oid
            messageHeadline
            committedDate
            author {
              name
              user { login }
            }
          }
        }
      }
    }
  }
}";

    private readonly IGitHubClient _client;

    /// <summary>Creates the service over the one API client.</summary>
    public GitHubCodeService(IGitHubClient client)
    {
        _client = client;
    }

    /// <inheritdoc />
    public async Task<RepositoryTree?> GetTreeAsync(string owner, string name, string branch, string path, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(owner);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(branch);

        var clean = CleanPath(path);

        var variables = new Dictionary<string, object?>
        {
            ["owner"] = owner,
            ["name"] = name,
            ["expression"] = branch + ":" + clean,
        };

        var data = await _client.QueryAsync<RepositoryObjectData>(TreeQuery, variables, ct).ConfigureAwait(false);
        var node = data.Repository?.Object;

        if (node is null || node.Entries is null)
        {
            // No repository, no such path, or a path that is a file rather than a folder: the screen
            // says the path is not there instead of showing an empty folder.
            return null;
        }

        var entries = new List<TreeEntry>();

        foreach (var entry in node.Entries)
        {
            if (string.IsNullOrEmpty(entry.Name))
            {
                continue;
            }

            var entryPath = clean.Length == 0 ? entry.Name! : clean + "/" + entry.Name;

            entries.Add(new TreeEntry(entry.Name!, entryPath, KindOf(entry.Type)));
        }

        // Folders first, then files, each alphabetically: the order GitHub's own file browser uses, so
        // a reader who knows the web interface finds the same thing in the same place.
        entries.Sort(static (left, right) =>
        {
            var rank = RankOf(left.Kind).CompareTo(RankOf(right.Kind));
            return rank != 0
                ? rank
                : string.Compare(left.Name, right.Name, StringComparison.OrdinalIgnoreCase);
        });

        return new RepositoryTree(owner + "/" + name, branch, clean, entries);
    }

    /// <inheritdoc />
    public async Task<CodeFile?> GetFileAsync(string owner, string name, string branch, string path, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(owner);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(branch);

        var clean = CleanPath(path);

        if (clean.Length == 0)
        {
            throw new ArgumentException("A file path is required.", nameof(path));
        }

        var variables = new Dictionary<string, object?>
        {
            ["owner"] = owner,
            ["name"] = name,
            ["expression"] = branch + ":" + clean,
            ["ref"] = branch,
            ["path"] = clean,
        };

        var data = await _client.QueryAsync<RepositoryFileData>(FileQuery, variables, ct).ConfigureAwait(false);
        var blob = data.Repository?.Blob;

        if (blob is null || string.Equals(blob.Typename, "Tree", StringComparison.Ordinal))
        {
            return null;
        }

        var size = blob.ByteSize ?? 0;
        var text = blob.Text ?? string.Empty;

        var state = blob.IsBinary == true
            ? CodeFileState.Binary
            : size > MaxDisplayedBytes || blob.IsTruncated == true
                ? CodeFileState.TooLarge
                : text.Length == 0
                    ? CodeFileState.Empty
                    : CodeFileState.Text;

        var shown = state == CodeFileState.Text ? text : string.Empty;

        return new CodeFile(
            owner + "/" + name,
            branch,
            clean,
            size,
            state,
            state == CodeFileState.Text ? CountLines(shown) : 0,
            shown,
            LastCommit(data.Repository?.Head?.History?.Nodes));
    }

    /// <inheritdoc />
    public async Task<CommitDetail?> GetCommitAsync(string owner, string name, string sha, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(owner);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(sha);

        if (sha.Length > MaxShaLength)
        {
            throw new ArgumentException("That is not a commit hash.", nameof(sha));
        }

        var path = "repos/" + Uri.EscapeDataString(owner) + "/" + Uri.EscapeDataString(name)
            + "/commits/" + Uri.EscapeDataString(sha);

        var commit = await _client.GetAsync<CommitResponse>(path, null, ct).ConfigureAwait(false);

        if (string.IsNullOrEmpty(commit.Sha))
        {
            return null;
        }

        var files = new List<ChangedFile>();

        foreach (var file in commit.Files ?? new List<CommitFileNode>())
        {
            if (string.IsNullOrEmpty(file.Filename))
            {
                continue;
            }

            files.Add(new ChangedFile(
                file.Filename!,
                StatusOf(file.Status),
                file.Additions,
                file.Deletions,
                file.Patch));
        }

        var message = commit.Commit?.Message ?? string.Empty;
        var author = commit.Author?.Login
            ?? commit.Commit?.Author?.Name
            ?? string.Empty;
        var when = commit.Commit?.Committer?.Date ?? commit.Commit?.Author?.Date ?? default;

        return new CommitDetail(
            owner + "/" + name,
            commit.Sha!,
            message,
            author,
            when,
            commit.Stats?.Additions ?? 0,
            commit.Stats?.Deletions ?? 0,
            files);
    }

    /// <summary>A path as GitHub writes it: no leading or trailing slash, no doubled slash.</summary>
    private static string CleanPath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return string.Empty;
        }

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

    private static TreeEntryKind KindOf(string? type) => type switch
    {
        "tree" => TreeEntryKind.Directory,
        "commit" => TreeEntryKind.Submodule,
        _ => TreeEntryKind.File,
    };

    private static int RankOf(TreeEntryKind kind) => kind switch
    {
        TreeEntryKind.Directory => 0,
        TreeEntryKind.File => 1,
        _ => 2,
    };

    private static CommitFileStatus StatusOf(string? status) => status switch
    {
        "added" => CommitFileStatus.Added,
        "removed" => CommitFileStatus.Removed,
        "renamed" => CommitFileStatus.Renamed,
        "modified" or "changed" => CommitFileStatus.Modified,
        _ => CommitFileStatus.Other,
    };

    /// <summary>Counts the lines of a text, so a reader hears how long a file is before reading it.</summary>
    private static int CountLines(string text)
    {
        if (text.Length == 0)
        {
            return 0;
        }

        var lines = 1;

        foreach (var character in text)
        {
            if (character == '\n')
            {
                lines++;
            }
        }

        return lines;
    }

    private static CommitSummary? LastCommit(List<CommitHistoryNode>? nodes)
    {
        var node = nodes is { Count: > 0 } ? nodes[0] : null;

        if (node is null || string.IsNullOrEmpty(node.Oid))
        {
            return null;
        }

        var login = node.Author?.User?.Login;
        var name = string.IsNullOrEmpty(login) ? node.Author?.Name ?? string.Empty : login!;

        return new CommitSummary(node.Oid!, node.MessageHeadline ?? string.Empty, name, node.CommittedDate);
    }

    /// <summary>data.repository, for the tree query.</summary>
    internal sealed class RepositoryObjectData
    {
        public ObjectRepositoryNode? Repository { get; set; }
    }

    /// <summary>data.repository, for the file query: the blob and the branch head side by side.</summary>
    internal sealed class RepositoryFileData
    {
        public FileRepositoryNode? Repository { get; set; }
    }

    /// <summary>data.repository.object.</summary>
    internal sealed class ObjectRepositoryNode
    {
        public ObjectNode? Object { get; set; }
    }

    /// <summary>data.repository with its two aliased objects.</summary>
    internal sealed class FileRepositoryNode
    {
        /// <summary>The path resolved as a blob.</summary>
        public ObjectNode? Blob { get; set; }

        /// <summary>The branch head, read only for the history of one path.</summary>
        public ObjectNode? Head { get; set; }
    }

    /// <summary>
    /// One object of the repository: a tree with its entries, or a blob with its size, or a commit with
    /// its history. The shape of the JSON decides which of these are filled.
    /// </summary>
    internal sealed class ObjectNode
    {
        [JsonPropertyName("__typename")]
        public string? Typename { get; set; }

        public List<TreeEntryNode>? Entries { get; set; }

        public long? ByteSize { get; set; }

        public bool? IsBinary { get; set; }

        public bool? IsTruncated { get; set; }

        public string? Text { get; set; }

        public HistoryConnection? History { get; set; }
    }

    /// <summary>One entry of a tree: its name and what it is.</summary>
    internal sealed class TreeEntryNode
    {
        public string? Name { get; set; }

        public string? Type { get; set; }
    }

    /// <summary>Commit.history, read for its first node.</summary>
    internal sealed class HistoryConnection
    {
        public List<CommitHistoryNode>? Nodes { get; set; }
    }

    /// <summary>One commit in a history.</summary>
    internal sealed class CommitHistoryNode
    {
        public string? Oid { get; set; }

        public string? MessageHeadline { get; set; }

        public DateTimeOffset CommittedDate { get; set; }

        public CommitAuthorNode? Author { get; set; }
    }

    /// <summary>Commit.author: the git name, and the GitHub login when the email matches an account.</summary>
    internal sealed class CommitAuthorNode
    {
        public string? Name { get; set; }

        public UserNode? User { get; set; }
    }

    /// <summary>A GitHub account, read only for its login.</summary>
    internal sealed class UserNode
    {
        public string? Login { get; set; }
    }

    /// <summary>The REST commit endpoint: the hash, the commit itself, the totals and the files.</summary>
    internal sealed class CommitResponse
    {
        public string? Sha { get; set; }

        public CommitBody? Commit { get; set; }

        public ActorNode? Author { get; set; }

        public StatsNode? Stats { get; set; }

        public List<CommitFileNode>? Files { get; set; }
    }

    /// <summary>The commit object inside a REST commit: message, author and committer.</summary>
    internal sealed class CommitBody
    {
        public string? Message { get; set; }

        public SignatureNode? Author { get; set; }

        public SignatureNode? Committer { get; set; }
    }

    /// <summary>A git signature: a name and a date, with no account attached.</summary>
    internal sealed class SignatureNode
    {
        public string? Name { get; set; }

        public DateTimeOffset? Date { get; set; }
    }

    /// <summary>The GitHub account that authored a commit, when GitHub can match it.</summary>
    internal sealed class ActorNode
    {
        public string? Login { get; set; }
    }

    /// <summary>The line totals of a whole commit.</summary>
    internal sealed class StatsNode
    {
        public int Additions { get; set; }

        public int Deletions { get; set; }
    }

    /// <summary>One changed file: its path, its status, its line counts and its unified diff.</summary>
    internal sealed class CommitFileNode
    {
        public string? Filename { get; set; }

        public string? Status { get; set; }

        public int Additions { get; set; }

        public int Deletions { get; set; }

        public string? Patch { get; set; }
    }
}
