namespace GhNvda.Services.PullRequests;

/// <summary>
/// One branch a pull request can be opened from or into. The name and the hash are GitHub's data and are
/// never translated; <see cref="IsDefault"/> is the branch GitHub names as the repository's default.
/// </summary>
public sealed record PullRequestBranch(string Name, string Sha, bool IsDefault);

/// <summary>
/// The branches of one repository, and the default branch GitHub named. The form opens on the default
/// branch as its base, because that is the branch a pull request almost always goes into.
/// </summary>
public sealed record PullRequestBranchList(IReadOnlyList<PullRequestBranch> Branches, string DefaultBranch)
{
    /// <summary>A repository whose branches could not be read, or that has none.</summary>
    public static PullRequestBranchList Empty { get; } = new(Array.Empty<PullRequestBranch>(), string.Empty);

    /// <summary>True when there is no branch to open a pull request from.</summary>
    public bool IsEmpty => Branches.Count == 0;

    /// <summary>
    /// The branch to select as the base: the one GitHub calls the default, or the first one when GitHub
    /// named none, so the form never starts on an empty selection.
    /// </summary>
    public string BaseSelection =>
        Branches.Any(branch => string.Equals(branch.Name, DefaultBranch, StringComparison.Ordinal))
            ? DefaultBranch
            : Branches.Count > 0 ? Branches[0].Name : string.Empty;

    /// <summary>
    /// The branch to select as the head: the first branch that is not the base, because a pull request
    /// from a branch into itself is refused. When every branch is the base, the base is returned and the
    /// screen's own guard says the two must differ.
    /// </summary>
    public string HeadSelection
    {
        get
        {
            var baseName = BaseSelection;

            foreach (var branch in Branches)
            {
                if (!string.Equals(branch.Name, baseName, StringComparison.Ordinal))
                {
                    return branch.Name;
                }
            }

            return baseName;
        }
    }
}

/// <summary>Which side of a diff a line comment is anchored to. GitHub's own two values.</summary>
public enum PullRequestDiffSide
{
    /// <summary>The new version of the file: an added line, or a context line.</summary>
    Right,

    /// <summary>The old version of the file: a removed line.</summary>
    Left,
}

/// <summary>
/// One comment on one line of a pull request's diff, as the caller asks for it. The commit is part of the
/// ask: GitHub anchors the comment to a commit, and a comment written against a newer commit is what keeps
/// it from reading as outdated on GitHub.
///
/// A suggestion is the same call with a body that carries GitHub's suggestion block, so there is one write
/// to GitHub for both, and one place a lost comment could hide.
/// </summary>
public sealed record PullRequestLineCommentDraft(
    string Path,
    int Line,
    PullRequestDiffSide Side,
    string CommitSha,
    string Body);

/// <summary>One line comment GitHub created: where it landed, who wrote it, and where it lives.</summary>
public sealed record PullRequestLineComment(
    long Id,
    string Path,
    int Line,
    PullRequestDiffSide Side,
    string AuthorLogin,
    string Body,
    DateTimeOffset CreatedAt,
    string HtmlUrl);

/// <summary>One comment inside a review conversation: who, when, what, and the line it is on.</summary>
public sealed record PullRequestThreadComment(
    string AuthorLogin,
    DateTimeOffset CreatedAt,
    string Body,
    string Path,
    int Line);

/// <summary>
/// One review conversation: a line or a range of the diff, every comment on it, and whether it has been
/// resolved. Resolving is GitHub's own act on a thread, so it is read and written by thread id.
/// </summary>
public sealed record PullRequestReviewThread(
    string Id,
    bool IsResolved,
    bool IsOutdated,
    string Path,
    int Line,
    IReadOnlyList<PullRequestThreadComment> Comments)
{
    /// <summary>True when the thread is anchored to a line this app can name.</summary>
    public bool HasLine => Line > 0;

    /// <summary>The same thread with a new resolved state, for the screen to render after the write.</summary>
    public PullRequestReviewThread WithResolved(bool resolved) => this with { IsResolved = resolved };
}

/// <summary>What resolving or unresolving a thread answered: its id and its new state.</summary>
public sealed record PullRequestThreadState(string Id, bool IsResolved);

/// <summary>Who a review can be asked from: an account, or a team of an organization.</summary>
public enum PullRequestReviewerKind
{
    /// <summary>One GitHub account.</summary>
    User,

    /// <summary>One team of the organization that owns the repository.</summary>
    Team,
}

/// <summary>
/// One reviewer a pull request asks, or may ask. A user is named by login and a team by slug, because those
/// are the two values GitHub's review-request endpoint takes.
/// </summary>
public sealed record PullRequestReviewer(PullRequestReviewerKind Kind, string Name)
{
    /// <summary>True when this reviewer is a team rather than an account.</summary>
    public bool IsTeam => Kind == PullRequestReviewerKind.Team;

    /// <summary>One account, by login.</summary>
    public static PullRequestReviewer User(string login) => new(PullRequestReviewerKind.User, login);

    /// <summary>One team, by slug.</summary>
    public static PullRequestReviewer Team(string slug) => new(PullRequestReviewerKind.Team, slug);
}

/// <summary>
/// Who can be asked for a review in one repository: the accounts GitHub lists as collaborators, and the
/// teams of its organization. A repository owned by a person has no teams, and an empty team list is a
/// fact about the repository rather than a failure.
/// </summary>
public sealed record PullRequestReviewerCandidates(IReadOnlyList<string> Users, IReadOnlyList<string> Teams)
{
    /// <summary>Nobody to ask, which the screen says instead of showing two empty lists.</summary>
    public static PullRequestReviewerCandidates Empty { get; } = new(Array.Empty<string>(), Array.Empty<string>());

    /// <summary>True when neither list holds anybody.</summary>
    public bool IsEmpty => Users.Count == 0 && Teams.Count == 0;
}
