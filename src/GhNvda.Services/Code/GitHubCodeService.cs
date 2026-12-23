using System.Globalization;
using System.Text.Json.Serialization;
using GhNvda.Contracts.Abstractions;
using GhNvda.Contracts.Models;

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

    /// <summary>
    /// One page of branches or tags. <c>refPrefix</c> decides which of the two comes back, and the node's
    /// name is the full ref ("refs/heads/main"), which this class strips before it reaches a screen:
    ///   https://docs.github.com/en/graphql/reference/objects#ref
    ///   https://docs.github.com/en/graphql/reference/objects#refconnection
    /// </summary>
    private const string RefsQuery = @"
query RepositoryRefs($owner: String!, $name: String!, $prefix: String!, $after: String) {
  repository(owner: $owner, name: $name) {
    refs(refPrefix: $prefix, first: 100, after: $after) {
      totalCount
      pageInfo {
        hasNextPage
        endCursor
      }
      nodes {
        name
      }
    }
  }
}";

    /// <summary>
    /// One file's blame, with the file's own text beside it in the same request: GitHub's blame reports
    /// line ranges and the commit behind each of them, not the lines themselves, so the text has to come
    /// from the blob or the screen could say who wrote a line without ever saying what the line is.
    ///   https://docs.github.com/en/graphql/reference/git#blame
    ///   https://docs.github.com/en/graphql/reference/git#blamerange
    /// </summary>
    private const string BlameQuery = @"
query FileBlame($owner: String!, $name: String!, $ref: String!, $expression: String!, $path: String!) {
  repository(owner: $owner, name: $name) {
    head: object(expression: $ref) {
      __typename
      ... on Commit {
        blame(path: $path) {
          ranges {
            startingLine
            endingLine
            commit {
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
    blob: object(expression: $expression) {
      __typename
      ... on Blob {
        byteSize
        isBinary
        isTruncated
        text
      }
    }
  }
}";

    /// <summary>How many ref pages the switch reads: three hundred branches or tags, far past any menu.</summary>
    private const int MaxRefPages = 3;

    /// <summary>The largest page the commits endpoint serves in one request.</summary>
    private const int MaxPageSize = 100;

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

    /// <inheritdoc />
    public async Task<RefList?> GetRefsAsync(string owner, string name, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(owner);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        var branches = await ReadRefsAsync(owner, name, "refs/heads/", CodeRefKind.Branch, ct).ConfigureAwait(false);

        if (branches is null)
        {
            return null;
        }

        var tags = await ReadRefsAsync(owner, name, "refs/tags/", CodeRefKind.Tag, ct).ConfigureAwait(false);

        if (tags is null)
        {
            return null;
        }

        var refs = new List<CodeRef>(branches.Value.Refs.Count + tags.Value.Refs.Count);
        refs.AddRange(branches.Value.Refs);
        refs.AddRange(tags.Value.Refs);

        return new RefList(owner + "/" + name, refs, branches.Value.Truncated || tags.Value.Truncated);
    }

    /// <inheritdoc />
    public async Task<PagedResult<CommitSummary>> GetCommitsAsync(
        string owner,
        string name,
        string branch,
        string? path,
        PagedRequest request,
        CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(owner);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(request);

        var pageSize = Math.Clamp(request.PageSize, 1, MaxPageSize);
        var page = PageOf(request.Cursor);
        var clean = CleanPath(path);

        var query = new Dictionary<string, string?>
        {
            ["per_page"] = pageSize.ToString(CultureInfo.InvariantCulture),
            ["page"] = page.ToString(CultureInfo.InvariantCulture),
        };

        if (!string.IsNullOrWhiteSpace(branch))
        {
            query["sha"] = branch;
        }

        // The commits endpoint takes a path and answers with the commits that touched it, which is a
        // file's history: https://docs.github.com/en/rest/commits/commits#list-commits
        if (clean.Length > 0)
        {
            query["path"] = clean;
        }

        var rows = await _client
            .GetAsync<List<CommitListItem>>(CommitsPath(owner, name), query, ct)
            .ConfigureAwait(false);

        var items = new List<CommitSummary>();

        foreach (var row in rows ?? new List<CommitListItem>())
        {
            if (string.IsNullOrEmpty(row.Sha))
            {
                continue;
            }

            items.Add(ToSummary(row));
        }

        // This endpoint reports no total, so the count is what has been loaded and a next page is offered
        // only while a full page came back: the screen then says how many it loaded rather than inventing
        // a total GitHub never sent.
        var loaded = ((page - 1) * pageSize) + items.Count;
        var next = items.Count == pageSize
            ? (page + 1).ToString(CultureInfo.InvariantCulture)
            : null;

        return new PagedResult<CommitSummary>(items, next, loaded);
    }

    /// <inheritdoc />
    public async Task<BlameFile?> GetBlameAsync(string owner, string name, string branch, string path, CancellationToken ct)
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
            ["ref"] = branch,
            ["expression"] = branch + ":" + clean,
            ["path"] = clean,
        };

        var data = await _client.QueryAsync<BlameData>(BlameQuery, variables, ct).ConfigureAwait(false);
        var blob = data.Repository?.Blob;

        if (blob is null)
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

        var ranges = data.Repository?.Head?.Blame?.Ranges;

        if (state != CodeFileState.Text || ranges is null || ranges.Count == 0)
        {
            return new BlameFile(
                owner + "/" + name,
                branch,
                clean,
                state,
                size,
                state == CodeFileState.Text ? CountLines(text) : 0,
                Array.Empty<BlameLine>());
        }

        var lines = SplitLines(text);
        var ordered = new List<BlameRangeNode>(ranges);
        ordered.Sort(static (left, right) => left.StartingLine.CompareTo(right.StartingLine));

        var blamed = new List<BlameLine>();

        foreach (var range in ordered)
        {
            var commit = range.Commit;

            if (commit is null || string.IsNullOrEmpty(commit.Oid))
            {
                continue;
            }

            var login = commit.Author?.User?.Login;
            var author = string.IsNullOrEmpty(login) ? commit.Author?.Name ?? string.Empty : login!;
            var first = Math.Max(1, range.StartingLine);
            var last = Math.Max(first, range.EndingLine);

            for (var number = first; number <= last && number <= lines.Length; number++)
            {
                blamed.Add(new BlameLine(
                    number,
                    commit.Oid!,
                    commit.MessageHeadline ?? string.Empty,
                    author,
                    commit.CommittedDate,
                    lines[number - 1]));
            }
        }

        return new BlameFile(
            owner + "/" + name,
            branch,
            clean,
            state,
            size,
            lines.Length,
            blamed);
    }

    /// <summary>
    /// One kind of ref, read page by page until GitHub says there is no more or the app's own limit is
    /// reached. Null when the repository itself is not there, so the screen can tell a missing repository
    /// apart from a repository with no tags.
    /// </summary>
    private async Task<(IReadOnlyList<CodeRef> Refs, bool Truncated)?> ReadRefsAsync(
        string owner,
        string name,
        string prefix,
        CodeRefKind kind,
        CancellationToken ct)
    {
        var refs = new List<CodeRef>();
        string? after = null;
        var page = 0;

        while (page < MaxRefPages)
        {
            var variables = new Dictionary<string, object?>
            {
                ["owner"] = owner,
                ["name"] = name,
                ["prefix"] = prefix,
                ["after"] = after,
            };

            var data = await _client.QueryAsync<RefsData>(RefsQuery, variables, ct).ConfigureAwait(false);
            var repository = data.Repository;

            if (repository is null)
            {
                return null;
            }

            var connection = repository.Refs;
            var nodes = connection?.Nodes;

            if (nodes is null || nodes.Count == 0)
            {
                return (refs, false);
            }

            foreach (var node in nodes)
            {
                var full = node.Name ?? string.Empty;

                if (!full.StartsWith(prefix, StringComparison.Ordinal))
                {
                    continue;
                }

                var shortName = full[prefix.Length..];

                if (shortName.Length == 0)
                {
                    continue;
                }

                refs.Add(new CodeRef(shortName, kind));
            }

            page++;

            var info = connection?.PageInfo;

            if (info is null || !info.HasNextPage || string.IsNullOrEmpty(info.EndCursor))
            {
                return (refs, false);
            }

            after = info.EndCursor;
        }

        return (refs, true);
    }

    /// <summary>One REST commit row as a commit line: the hash, its message, who wrote it and when.</summary>
    private static CommitSummary ToSummary(CommitListItem row)
    {
        var login = row.Author?.Login;
        var author = string.IsNullOrEmpty(login)
            ? row.Commit?.Author?.Name ?? string.Empty
            : login!;

        var when = row.Commit?.Committer?.Date ?? row.Commit?.Author?.Date ?? default;

        return new CommitSummary(row.Sha!, row.Commit?.Message ?? string.Empty, author, when);
    }

    /// <summary>The page a cursor names. An absent or unreadable cursor is the first page.</summary>
    private static int PageOf(string? cursor) =>
        int.TryParse(cursor, NumberStyles.Integer, CultureInfo.InvariantCulture, out var page) && page > 0
            ? page
            : 1;

    /// <summary>
    /// A text as the lines a blame counts. A file that ends with a line break has no empty line after it,
    /// so the trailing empty element is dropped: a blame that reported one line more than the file has
    /// would put the last line numbers off by one.
    /// </summary>
    private static string[] SplitLines(string text)
    {
        if (text.Length == 0)
        {
            return Array.Empty<string>();
        }

        var normalized = text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');
        var lines = normalized.Split('\n');

        return lines.Length > 0 && lines[^1].Length == 0
            ? lines[..^1]
            : lines;
    }

    private static string CommitsPath(string owner, string name) =>
        "repos/" + Uri.EscapeDataString(owner) + "/" + Uri.EscapeDataString(name) + "/commits";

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

        /// <summary>The blame of a commit at one path, which only the blame query asks for.</summary>
        public BlameConnection? Blame { get; set; }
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

    /// <summary>data.repository for the refs query.</summary>
    internal sealed class RefsData
    {
        public RefsRepositoryNode? Repository { get; set; }
    }

    /// <summary>data.repository with its refs connection.</summary>
    internal sealed class RefsRepositoryNode
    {
        public RefsConnection? Refs { get; set; }
    }

    /// <summary>One page of refs: their names, the total and the cursor for the next page.</summary>
    internal sealed class RefsConnection
    {
        public int TotalCount { get; set; }

        public RefsPageInfo? PageInfo { get; set; }

        public List<RefNode>? Nodes { get; set; }
    }

    /// <summary>PageInfo of a refs connection.</summary>
    internal sealed class RefsPageInfo
    {
        public bool HasNextPage { get; set; }

        public string? EndCursor { get; set; }
    }

    /// <summary>One ref, read only for its name, which GitHub writes as "refs/heads/main".</summary>
    internal sealed class RefNode
    {
        public string? Name { get; set; }
    }

    /// <summary>data.repository for the blame query: the commit whose blame was asked for, and the blob.</summary>
    internal sealed class BlameData
    {
        public BlameRepositoryNode? Repository { get; set; }
    }

    /// <summary>data.repository with the two aliased objects the blame query reads.</summary>
    internal sealed class BlameRepositoryNode
    {
        /// <summary>The ref resolved as a commit, which is where blame lives.</summary>
        public ObjectNode? Head { get; set; }

        /// <summary>The path resolved as a blob, read for its text.</summary>
        public ObjectNode? Blob { get; set; }
    }

    /// <summary>Commit.blame: the ranges that cover the file.</summary>
    internal sealed class BlameConnection
    {
        public List<BlameRangeNode>? Ranges { get; set; }
    }

    /// <summary>One contiguous block of lines last changed by the same commit.</summary>
    internal sealed class BlameRangeNode
    {
        public int StartingLine { get; set; }

        public int EndingLine { get; set; }

        public CommitHistoryNode? Commit { get; set; }
    }

    /// <summary>One row of the REST commits list: the hash, the commit itself and the account behind it.</summary>
    internal sealed class CommitListItem
    {
        [JsonPropertyName("sha")]
        public string? Sha { get; set; }

        [JsonPropertyName("commit")]
        public CommitBody? Commit { get; set; }

        [JsonPropertyName("author")]
        public ActorNode? Author { get; set; }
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
