using System.Text;
using System.Text.Json.Serialization;
using GhNvda.Contracts.Abstractions;
using GhNvda.Contracts.Models;
using GhNvda.Services.Api;
using LibGit2Sharp;

namespace GhNvda.Services.Wiki;

/// <summary>
/// The wiki, as a git client: every read and every write is a real operation on
/// <c>https://github.com/{owner}/{repo}.wiki.git</c>, which is the only place a wiki exists.
///
/// One clone per call, and the clone is deleted before the call returns:
///   read     clone, walk the tree for the page list, read the one page asked for;
///   write    clone, change one file, commit, push, then fetch and read the wiki back from the remote
///            commit, so what the screen shows next is what GitHub holds and not what the app hoped it wrote.
///
/// Three decisions worth naming:
///   the token is the account's own, sent as the password of an HTTPS git credential, so a private
///   repository's wiki is read and written with the permission the account already has;
///   a push that the remote refuses because someone else pushed first is a conflict, never a force: the
///   other writer's page is not overwritten, and the caller is handed the wiki as it is now;
///   the whole git call runs on a thread-pool thread, because libgit2 is synchronous and a clone must
///   never run on the thread that draws the window.
///
/// libgit2 is carried inside the app (LibGit2Sharp and its native library, one file per platform), so the
/// reader needs no git installation, no setup and no administrator rights.
/// </summary>
public sealed class GitWikiService : IWikiService
{
    /// <summary>The largest page this app will hold in memory and show.</summary>
    public const int MaxCharacters = 1_000_000;

    /// <summary>The page GitHub creates first, and the one the screen opens on.</summary>
    public const string HomePage = "Home";

    /// <summary>The file GitHub's own first page is stored as.</summary>
    public const string HomeFile = "Home.md";

    /// <summary>
    /// The extensions GitHub's wiki renders as pages. Every other file in the repository is an image or an
    /// attachment, and listing one as a page would offer a reader a file that has no text to read.
    /// https://docs.github.com/en/communities/documenting-your-project-with-wikis/adding-or-editing-wiki-pages
    /// </summary>
    private static readonly HashSet<string> PageExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".md", ".markdown", ".mdown", ".mkd", ".mkdn",
        ".rst", ".rest", ".textile", ".org", ".creole",
        ".mediawiki", ".wiki", ".adoc", ".asciidoc", ".pod", ".rdoc",
    };

    /// <summary>The characters Windows does not allow in a file name, plus the two path separators.</summary>
    private static readonly char[] ForbiddenNameCharacters = { '\\', '/', ':', '*', '?', '"', '<', '>', '|' };

    private readonly IAccessTokenProvider _tokens;
    private readonly IGitHubClient _client;
    private readonly Func<string, string, string> _wikiUrl;

    /// <summary>
    /// Creates the service. <paramref name="wikiUrl"/> exists for the tests, which point it at a repository
    /// on disk instead of GitHub; the app passes nothing and gets GitHub's own address.
    /// </summary>
    public GitWikiService(
        IAccessTokenProvider tokens,
        IGitHubClient client,
        Func<string, string, string>? wikiUrl = null)
    {
        _tokens = tokens;
        _client = client;
        _wikiUrl = wikiUrl ?? DefaultWikiUrl;
    }

    /// <inheritdoc />
    public async Task<WikiSnapshot> GetSnapshotAsync(string owner, string name, string? pageName, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(owner);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        var token = await _tokens.GetTokenAsync(ct).ConfigureAwait(false);

        try
        {
            return await Task.Run(
                () => WithClone(
                    owner,
                    name,
                    token,
                    string.Empty,
                    repo => Snapshot(repo, owner, name, pageName)),
                ct).ConfigureAwait(false);
        }
        catch (MissingRepositoryException)
        {
            throw await UnavailableAsync(owner, name, ct).ConfigureAwait(false);
        }
        catch (UnauthorizedRepositoryException)
        {
            throw new WikiUnavailableException(WikiUnavailableReason.NotVisible, owner, name);
        }
    }

    /// <inheritdoc />
    public Task<WikiSnapshot> CreatePageAsync(
        string owner,
        string name,
        WikiPageDraft draft,
        WikiAuthor author,
        CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(owner);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(draft);

        if (draft.IsMissingName)
        {
            throw new GitHubException(GitHubError.Create(
                GitHubErrorKind.Validation,
                WikiOperations.PageCreate,
                "A page with no name cannot be created."));
        }

        var fileName = FileName(draft.PageName);
        var content = draft.Markdown ?? string.Empty;

        return WriteAsync(owner, name, author, (repo, token) =>
        {
            var tree = CurrentTree(repo);
            var existing = FindEntry(tree, draft.PageName);

            if (existing is not null)
            {
                throw new WikiPageExistsException(
                    DisplayName(existing.Path),
                    Snapshot(repo, owner, name, DisplayName(existing.Path)));
            }

            var full = Path.Combine(
                repo.Info.WorkingDirectory,
                fileName.Replace('/', Path.DirectorySeparatorChar));

            var directory = Path.GetDirectoryName(full);

            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            File.WriteAllText(full, content, new UTF8Encoding(false));
            Commands.Stage(repo, fileName);

            Commit(repo, author, "GhNvda: create " + DisplayName(fileName));
            Push(repo, token, author);
            Fetch(repo, token, author);

            return Snapshot(repo, owner, name, DisplayName(fileName));
        }, ct);
    }

    /// <inheritdoc />
    public Task<WikiSnapshot> UpdatePageAsync(
        string owner,
        string name,
        WikiPageEdit edit,
        WikiAuthor author,
        CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(owner);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(edit);

        if (edit.IsMissingName)
        {
            throw new GitHubException(GitHubError.Create(
                GitHubErrorKind.Validation,
                WikiOperations.PageUpdate,
                "An edit with no page name cannot be written."));
        }

        var content = edit.Markdown ?? string.Empty;

        return WriteAsync(owner, name, author, (repo, token) =>
        {
            var entry = FindEntry(CurrentTree(repo), edit.PageName) ?? throw PageNotFound(owner, name, edit.PageName);

            var full = Path.Combine(
                repo.Info.WorkingDirectory,
                entry.Path.Replace('/', Path.DirectorySeparatorChar));

            File.WriteAllText(full, content, new UTF8Encoding(false));
            Commands.Stage(repo, entry.Path);

            Commit(repo, author, "GhNvda: update " + DisplayName(entry.Path));
            Push(repo, token, author);
            Fetch(repo, token, author);

            return Snapshot(repo, owner, name, DisplayName(entry.Path));
        }, ct);
    }

    /// <inheritdoc />
    public Task<WikiSnapshot> DeletePageAsync(
        string owner,
        string name,
        string pageName,
        WikiAuthor author,
        CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(owner);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(pageName);

        return WriteAsync(owner, name, author, (repo, token) =>
        {
            var entry = FindEntry(CurrentTree(repo), pageName) ?? throw PageNotFound(owner, name, pageName);

            Commands.Remove(repo, entry.Path);

            Commit(repo, author, "GhNvda: delete " + DisplayName(entry.Path));
            Push(repo, token, author);
            Fetch(repo, token, author);

            return Snapshot(repo, owner, name, null);
        }, ct);
    }

    /// <summary>
    /// The page name as the wiki stores it: no leading or trailing space, spaces as dashes, and the
    /// <c>.md</c> suffix the file carries. A name that already ends in a page extension is left alone, so
    /// pasting a file name from GitHub's own address bar works.
    /// </summary>
    public static string FileName(string pageName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pageName);

        var trimmed = pageName.Trim().Trim('/').Replace(' ', '-');

        return PageExtensions.Contains(Path.GetExtension(trimmed)) ? trimmed : trimmed + ".md";
    }

    /// <summary>The name the wiki shows for a file: its path without the extension, dashes as spaces.</summary>
    public static string DisplayName(string filePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);

        var extension = Path.GetExtension(filePath);
        var withoutExtension = extension.Length == 0 ? filePath : filePath[..^extension.Length];

        var segments = withoutExtension.Split('/');

        for (var index = 0; index < segments.Length; index++)
        {
            segments[index] = segments[index].Replace('-', ' ');
        }

        return string.Join('/', segments);
    }

    /// <summary>
    /// Whether a typed name can become a file at the root of the wiki. The rule is Windows' own, because
    /// the file is written on Windows before it is pushed: no separator, no reserved character, no name made
    /// only of dots or spaces.
    /// </summary>
    public static bool IsValidNewName(string pageName)
    {
        if (string.IsNullOrWhiteSpace(pageName))
        {
            return false;
        }

        var trimmed = pageName.Trim();

        if (trimmed.IndexOfAny(ForbiddenNameCharacters) >= 0)
        {
            return false;
        }

        var withoutExtension = Path.GetExtension(trimmed) is { Length: > 0 } extension
            ? trimmed[..^extension.Length]
            : trimmed;

        if (withoutExtension.Trim(' ', '.').Length == 0)
        {
            return false;
        }

        return !withoutExtension.EndsWith(".", StringComparison.Ordinal);
    }

    /// <summary>
    /// The address a person opens in a browser to read the same page, with the page's own name in the form
    /// GitHub's web interface uses: spaces as dashes and no extension.
    /// </summary>
    public static string WebUrl(string owner, string name, string pageName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(owner);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(pageName);

        var display = Path.GetExtension(pageName) is { Length: > 0 } extension
            && PageExtensions.Contains(extension)
                ? pageName[..^extension.Length]
                : pageName;

        var segments = display.Split('/').Select(segment => Uri.EscapeDataString(segment.Replace(' ', '-')));

        return "https://github.com/"
            + Uri.EscapeDataString(owner) + "/"
            + Uri.EscapeDataString(name) + "/wiki/"
            + string.Join('/', segments);
    }

    /// <summary>GitHub's own wiki address for one repository.</summary>
    public static string DefaultWikiUrl(string owner, string name) =>
        "https://github.com/" + owner + "/" + name + ".wiki.git";

    /// <summary>
    /// The one write path: clone, change, push, read back. Everything the caller can see after a write came
    /// from GitHub, and the clone is gone before this returns.
    /// </summary>
    private async Task<WikiSnapshot> WriteAsync(
        string owner,
        string name,
        WikiAuthor? author,
        Func<Repository, string, WikiSnapshot> work,
        CancellationToken ct)
    {
        var token = await _tokens.GetTokenAsync(ct).ConfigureAwait(false);
        var who = author ?? new WikiAuthor(string.Empty);

        try
        {
            return await Task.Run(
                () => WithClone(owner, name, token, who.Login, repo => work(repo, token)),
                ct).ConfigureAwait(false);
        }
        catch (MissingRepositoryException)
        {
            throw await UnavailableAsync(owner, name, ct).ConfigureAwait(false);
        }
        catch (UnauthorizedRepositoryException)
        {
            throw new WikiUnavailableException(WikiUnavailableReason.NotVisible, owner, name);
        }
    }

    /// <summary>
    /// Clones into a temporary folder, runs <paramref name="work"/>, and deletes the folder whatever
    /// happened. A refused push becomes a conflict carrying the wiki as it is now, which is read back here
    /// so the caller never has to clone again to find out what the other writer did.
    /// </summary>
    private T WithClone<T>(string owner, string name, string token, string login, Func<Repository, T> work)
    {
        var path = Path.Combine(Path.GetTempPath(), "GhNvda-wiki-" + Guid.NewGuid().ToString("N"));

        try
        {
            using var repo = Clone(owner, name, path, token, login);

            try
            {
                return work(repo);
            }
            catch (PushRejectedException rejected)
            {
                var snapshot = TrySnapshotAfterRefusal(repo, owner, name, token, login);

                throw new WikiConflictException(
                    "The wiki changed on GitHub before this push, so the push was refused.",
                    snapshot,
                    rejected.InnerException ?? rejected);
            }
        }
        finally
        {
            DeleteDirectory(path);
        }
    }

    /// <summary>Clones the wiki, and says which of the three kinds of "cannot open it" this was.</summary>
    private Repository Clone(string owner, string name, string path, string token, string login)
    {
        var url = _wikiUrl(owner, name);

        var options = new CloneOptions
        {
            Checkout = true,
            FetchOptions =
            {
                CredentialsProvider = (_, _, _) => Credentials(token, login),
            },
        };

        try
        {
            // Clone returns the path of the working directory it created, not a handle: the repository is
            // opened from that path.
            var workdir = Repository.Clone(url, path, options);

            return new Repository(workdir);
        }
        catch (RepositoryNotFoundException exception)
        {
            throw new MissingRepositoryException(exception);
        }
        catch (LibGit2SharpException exception) when (IsMissing(exception))
        {
            throw new MissingRepositoryException(exception);
        }
        catch (LibGit2SharpException exception) when (IsUnauthorized(exception))
        {
            throw new UnauthorizedRepositoryException(exception);
        }
        catch (LibGit2SharpException exception)
        {
            throw new GitHubException(
                GitHubError.Create(
                    GitHubErrorKind.Network,
                    WikiOperations.Pages,
                    "The wiki could not be read: " + exception.Message),
                exception);
        }
    }

    /// <summary>
    /// The credential GitHub accepts for a git operation over HTTPS: any user name with the token as the
    /// password. The account's own login is sent when it is known, because that is what GitHub's audit
    /// trail records.
    /// </summary>
    private static UsernamePasswordCredentials Credentials(string token, string login) =>
        new()
        {
            Username = string.IsNullOrWhiteSpace(login) ? "x-access-token" : login,
            Password = token,
        };

    /// <summary>Writes one commit as the signed-in account.</summary>
    private static void Commit(Repository repo, WikiAuthor? author, string message)
    {
        var who = author ?? new WikiAuthor(string.Empty);
        var signature = new Signature(who.Name, who.Email, DateTimeOffset.Now);

        repo.Commit(message, signature, signature);
    }

    /// <summary>Pushes the one branch this clone is on, and turns a refusal into a conflict.</summary>
    private static void Push(Repository repo, string token, WikiAuthor? author)
    {
        var login = author?.Login ?? string.Empty;
        var remote = repo.Network.Remotes["origin"]
            ?? throw new GitHubException(GitHubError.Create(
                GitHubErrorKind.Unknown,
                WikiOperations.Pages,
                "The wiki clone has no origin remote."));

        try
        {
            repo.Network.Push(
                remote,
                "refs/heads/" + repo.Head.FriendlyName,
                new PushOptions { CredentialsProvider = (_, _, _) => Credentials(token, login) });
        }
        catch (LibGit2SharpException exception) when (IsPushRejected(exception))
        {
            throw new PushRejectedException(exception);
        }
        catch (LibGit2SharpException exception) when (IsUnauthorized(exception))
        {
            throw new UnauthorizedRepositoryException(exception);
        }
    }

    /// <summary>Brings the remote-tracking branch up to date, so the next read is GitHub's own copy.</summary>
    private static void Fetch(Repository repo, string token, WikiAuthor? author)
    {
        var login = author?.Login ?? string.Empty;
        var remote = repo.Network.Remotes["origin"];

        if (remote is null)
        {
            return;
        }

        try
        {
            repo.Network.Fetch(
                remote.Name,
                Array.Empty<string>(),
                new FetchOptions { CredentialsProvider = (_, _, _) => Credentials(token, login) });
        }
        catch (LibGit2SharpException)
        {
            // The push already succeeded, so the write stands. The snapshot then falls back to the commit
            // that was pushed, which is the same content GitHub now holds.
        }
    }

    /// <summary>
    /// The wiki as it is after a refused push: fetched, then read. When the fetch fails too, the snapshot is
    /// null and the screen says only that the push was refused.
    /// </summary>
    private WikiSnapshot? TrySnapshotAfterRefusal(
        Repository repo,
        string owner,
        string name,
        string token,
        string login)
    {
        try
        {
            Fetch(repo, token, new WikiAuthor(login));
            return Snapshot(repo, owner, name, null);
        }
        catch (Exception exception) when (exception is LibGit2SharpException or GitHubException)
        {
            return null;
        }
    }

    /// <summary>
    /// One reading of the wiki: the page list, and the page asked for, both from the same tree. After a push
    /// the tree is the remote-tracking branch's, so the list and the page are GitHub's copy.
    /// </summary>
    private static WikiSnapshot Snapshot(Repository repo, string owner, string name, string? pageName)
    {
        var tree = CurrentTree(repo);
        var pages = new List<WikiPageEntry>();
        var page = default(WikiPage);

        if (tree is not null)
        {
            Collect(tree, string.Empty, pages);

            pages.Sort(static (left, right) =>
                left.IsHome != right.IsHome
                    ? left.IsHome ? -1 : 1
                    : string.CompareOrdinal(left.PageName, right.PageName));

            if (!string.IsNullOrWhiteSpace(pageName))
            {
                var entry = FindEntry(tree, pageName);

                if (entry is not null)
                {
                    page = ReadPage(entry, owner, name);
                }
            }
        }

        return new WikiSnapshot(owner + "/" + name, pages, page);
    }

    /// <summary>
    /// The tree the wiki is read from: the remote-tracking branch when it exists, which is what GitHub holds
    /// after a fetch, and the checked-out commit otherwise.
    /// </summary>
    private static Tree? CurrentTree(Repository repo)
    {
        var branch = repo.Head.FriendlyName;

        var remote = repo.Lookup<Commit>("refs/remotes/origin/" + branch)
            ?? repo.Head.Tip;

        return remote?.Tree;
    }

    /// <summary>Every page file in the tree, at any depth, with its path from the repository root.</summary>
    private static void Collect(Tree tree, string prefix, List<WikiPageEntry> pages)
    {
        foreach (var entry in tree)
        {
            if (entry.TargetType == TreeEntryTargetType.Tree && entry.Target is Tree subdirectory)
            {
                Collect(subdirectory, prefix + entry.Name + "/", pages);
                continue;
            }

            if (entry.TargetType != TreeEntryTargetType.Blob)
            {
                continue;
            }

            if (!PageExtensions.Contains(Path.GetExtension(entry.Name)))
            {
                continue;
            }

            var path = prefix + entry.Name;

            pages.Add(new WikiPageEntry(
                DisplayName(path),
                path,
                string.Equals(path, HomeFile, StringComparison.OrdinalIgnoreCase)));
        }
    }

    /// <summary>The page file a name refers to: its file name, its display name, or its path as typed.</summary>
    private static TreeEntry? FindEntry(Tree? tree, string pageName)
    {
        if (tree is null || string.IsNullOrWhiteSpace(pageName))
        {
            return null;
        }

        var typed = pageName.Trim();
        var fileName = FileName(typed);
        var display = DisplayName(fileName);

        foreach (var (path, entry) in Blobs(tree))
        {
            if (!PageExtensions.Contains(Path.GetExtension(path)))
            {
                continue;
            }

            if (string.Equals(path, typed, StringComparison.OrdinalIgnoreCase)
                || string.Equals(path, fileName, StringComparison.OrdinalIgnoreCase)
                || string.Equals(DisplayName(path), display, StringComparison.OrdinalIgnoreCase))
            {
                return entry;
            }
        }

        return null;
    }

    /// <summary>Every blob in the tree, at any depth, with its path from the repository root.</summary>
    private static IEnumerable<(string Path, TreeEntry Entry)> Blobs(Tree tree)
    {
        var stack = new Stack<(Tree Tree, string Prefix)>();
        stack.Push((tree, string.Empty));

        while (stack.Count > 0)
        {
            var (current, prefix) = stack.Pop();

            foreach (var entry in current)
            {
                if (entry.TargetType == TreeEntryTargetType.Tree && entry.Target is Tree subdirectory)
                {
                    stack.Push((subdirectory, prefix + entry.Name + "/"));
                    continue;
                }

                if (entry.TargetType == TreeEntryTargetType.Blob)
                {
                    yield return (prefix + entry.Name, entry);
                }
            }
        }
    }

    /// <summary>
    /// One page's text. A page past the ceiling is reported as too large with its size and its address, and
    /// none of it is shown: half a page presented as the page is the one outcome this app never produces.
    /// </summary>
    private static WikiPage ReadPage(TreeEntry entry, string owner, string name)
    {
        var path = entry.Path;
        var pageName = DisplayName(path);
        var webUrl = WebUrl(owner, name, pageName);

        if (entry.Target is not Blob blob)
        {
            return new WikiPage(owner + "/" + name, pageName, string.Empty, webUrl, 0, TooLarge: false);
        }

        if (blob.Size > MaxCharacters)
        {
            return new WikiPage(
                owner + "/" + name,
                pageName,
                string.Empty,
                webUrl,
                (int)Math.Min(blob.Size, int.MaxValue),
                TooLarge: true);
        }

        var text = blob.GetContentText();

        if (text.Length > MaxCharacters)
        {
            return new WikiPage(owner + "/" + name, pageName, string.Empty, webUrl, text.Length, TooLarge: true);
        }

        return new WikiPage(owner + "/" + name, pageName, text, webUrl, text.Length, TooLarge: false);
    }

    /// <summary>A page the caller named that the wiki does not hold.</summary>
    private static GitHubException PageNotFound(string owner, string name, string pageName) =>
        new(GitHubError.Create(
            GitHubErrorKind.NotFound,
            WikiOperations.Page,
            $"The wiki of {owner}/{name} has no page named {pageName}."));

    /// <summary>
    /// Which of the three "there is no wiki here" cases this is. The clone's 404 alone cannot tell them
    /// apart, so the repository's own record is read: it says whether the wiki is switched on, and whether
    /// the account can see the repository at all.
    /// </summary>
    private async Task<WikiUnavailableException> UnavailableAsync(string owner, string name, CancellationToken ct)
    {
        try
        {
            var repository = await _client
                .GetAsync<WikiRepositoryPayload>(
                    "repos/" + Uri.EscapeDataString(owner) + "/" + Uri.EscapeDataString(name),
                    null,
                    ct)
                .ConfigureAwait(false);

            return new WikiUnavailableException(
                repository.HasWiki ? WikiUnavailableReason.NotInitialized : WikiUnavailableReason.Disabled,
                owner,
                name);
        }
        catch (GitHubException failure) when (failure.Error.Kind == GitHubErrorKind.NotFound)
        {
            return new WikiUnavailableException(WikiUnavailableReason.NotVisible, owner, name);
        }
        catch (GitHubException)
        {
            // The repository's record could not be read either, so the most common case is assumed: a
            // repository whose wiki was never created.
            return new WikiUnavailableException(WikiUnavailableReason.NotInitialized, owner, name);
        }
    }

    /// <summary>Deletes the clone, with a few retries because Windows holds a file briefly after a write.</summary>
    private static void DeleteDirectory(string path)
    {
        for (var attempt = 0; attempt < 4; attempt++)
        {
            try
            {
                if (!Directory.Exists(path))
                {
                    return;
                }

                ClearReadOnly(path);
                Directory.Delete(path, recursive: true);
                return;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                if (attempt == 3)
                {
                    // A folder left in the temp directory is not worth failing a write that already
                    // reached GitHub, and Windows cleans the temp directory itself.
                    return;
                }

                Thread.Sleep(80 * (attempt + 1));
            }
        }
    }

    /// <summary>Git writes some files read-only, and a read-only file cannot be deleted on Windows.</summary>
    private static void ClearReadOnly(string path)
    {
        foreach (var file in Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories))
        {
            var attributes = File.GetAttributes(file);

            if ((attributes & FileAttributes.ReadOnly) != 0)
            {
                File.SetAttributes(file, attributes & ~FileAttributes.ReadOnly);
            }
        }
    }

    /// <summary>The clone's 404: the wiki repository does not exist yet, or not for this account.</summary>
    private static bool IsMissing(LibGit2SharpException exception) =>
        Mentions(exception, "not found")
        || Mentions(exception, "404")
        || Mentions(exception, "no such file")
        || Mentions(exception, "cannot find")
        || Mentions(exception, "could not find repository")
        || Mentions(exception, "does not exist");

    /// <summary>A clone or a push the account may not make.</summary>
    private static bool IsUnauthorized(LibGit2SharpException exception) =>
        Mentions(exception, "authentication")
        || Mentions(exception, "401")
        || Mentions(exception, "403")
        || Mentions(exception, "credentials");

    /// <summary>A push the remote refused because it would not fast-forward.</summary>
    public static bool IsPushRejected(LibGit2SharpException exception) =>
        Mentions(exception, "non-fast-forward")
        || Mentions(exception, "rejected")
        || Mentions(exception, "not present locally")
        || Mentions(exception, "fetch first");

    private static bool Mentions(LibGit2SharpException exception, string text) =>
        exception.Message.Contains(text, StringComparison.OrdinalIgnoreCase);

    /// <summary>The repository fields this service reads: whether the wiki feature is switched on.</summary>
    private sealed record WikiRepositoryPayload
    {
        [JsonPropertyName("has_wiki")]
        public bool HasWiki { get; init; }
    }

    /// <summary>The clone found no wiki repository: it was never created, or the account cannot see it.</summary>
    private sealed class MissingRepositoryException : Exception
    {
        public MissingRepositoryException(Exception inner) : base(inner.Message, inner)
        {
        }
    }

    /// <summary>The account's token was refused by the git host.</summary>
    private sealed class UnauthorizedRepositoryException : Exception
    {
        public UnauthorizedRepositoryException(Exception inner) : base(inner.Message, inner)
        {
        }
    }

    /// <summary>The remote refused the push because someone else pushed first.</summary>
    private sealed class PushRejectedException : Exception
    {
        public PushRejectedException(Exception inner) : base(inner.Message, inner)
        {
        }
    }
}
