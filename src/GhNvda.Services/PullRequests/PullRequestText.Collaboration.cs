using System.Text;
using GhNvda.Contracts.Formatting;
using GhNvda.Contracts.Localization;
using GhNvda.Contracts.Models;

namespace GhNvda.Services.PullRequests;

/// <summary>
/// The sentences this pass adds to <see cref="PullRequestText"/>: opening a pull request, commenting on one
/// line of its diff, suggesting a change, the review conversations and their resolve state, asking for a
/// review, and the merge method with the reasons GitHub refuses one.
///
/// The same rule holds as in the rest of the type: a path, a branch name, a login, a team slug and a hash
/// are GitHub's data, so each one is isolated with <see cref="Bidi.Isolate"/> before it enters an Arabic
/// sentence, and every sentence itself is catalog text.
/// </summary>
public static partial class PullRequestText
{
    // -----------------------------------------------------------------------------------------------
    // Opening a pull request
    // -----------------------------------------------------------------------------------------------

    /// <summary>The heading of the new-pull-request form: what it opens and where.</summary>
    public static string ComposeHeading(string repositoryFullName) =>
        Strings.Format(Ar.Pr.Compose.Heading, Bidi.Isolate(repositoryFullName));

    /// <summary>One branch as the two branch lists show it, saying which one GitHub calls the default.</summary>
    public static string BranchRow(PullRequestBranch branch)
    {
        ArgumentNullException.ThrowIfNull(branch);

        return branch.IsDefault
            ? Strings.Format(Ar.Pr.Compose.Branch.Default, Bidi.Isolate(branch.Name))
            : Bidi.Isolate(branch.Name);
    }

    /// <summary>
    /// The question the form asks before anything is opened: the repository, both branches, the title and
    /// whether the pull request will notify anybody. One fact per line, so a reader can step through it.
    /// </summary>
    public static string ComposeQuestion(string repositoryFullName, string head, string baseBranch, string title, bool draft)
    {
        return Strings.Format(
            Ar.Pr.Compose.Confirm.Question,
            Bidi.Isolate(repositoryFullName),
            Bidi.Isolate(head),
            Bidi.Isolate(baseBranch),
            Bidi.Isolate(title),
            draft ? Ar.Pr.Compose.State.Draft : Ar.Pr.Compose.State.Ready);
    }

    /// <summary>What opening a pull request produced: its number and the repository it lives in.</summary>
    public static string Created(int number, string repositoryFullName) =>
        Strings.Format(Ar.Pr.Compose.Created, NumberText.Format(number), Bidi.Isolate(repositoryFullName));

    /// <summary>Why a pull request was not opened, with the failure's own Arabic sentence.</summary>
    public static string ComposeFailed(GitHubError error)
    {
        ArgumentNullException.ThrowIfNull(error);

        return Strings.Format(Ar.Pr.Compose.Failed, ErrorText.Body(error));
    }

    // -----------------------------------------------------------------------------------------------
    // One line of the diff
    // -----------------------------------------------------------------------------------------------

    /// <summary>The line number a comment on this diff line is anchored to: the new side when there is one.</summary>
    public static int LineNumberOf(DiffLine line)
    {
        ArgumentNullException.ThrowIfNull(line);

        return line.NewNumber ?? line.OldNumber ?? 0;
    }

    /// <summary>Which side of the diff this line belongs to. A removed line lives on the old side only.</summary>
    public static PullRequestDiffSide SideOf(DiffLine line)
    {
        ArgumentNullException.ThrowIfNull(line);

        return line.Kind == DiffLineKind.Removed ? PullRequestDiffSide.Left : PullRequestDiffSide.Right;
    }

    /// <summary>
    /// Whether GitHub accepts a comment on this line: every line that carries a number, which is every line
    /// but a hunk header.
    /// </summary>
    public static bool CanComment(DiffLine line)
    {
        ArgumentNullException.ThrowIfNull(line);

        return line.Kind != DiffLineKind.HunkHeader && LineNumberOf(line) > 0;
    }

    /// <summary>
    /// Whether GitHub accepts a suggestion on this line: only on the new side, so an added line or a
    /// context line. A suggestion on a removed line is refused by GitHub, so it is not offered here.
    /// </summary>
    public static bool CanSuggest(DiffLine line)
    {
        ArgumentNullException.ThrowIfNull(line);

        return line.Kind is DiffLineKind.Added or DiffLineKind.Context;
    }

    /// <summary>What kind of line this is, in one Arabic phrase.</summary>
    public static string LineKindName(DiffLineKind kind) => kind switch
    {
        DiffLineKind.Added => Ar.Pr.Line.Kind.Added,
        DiffLineKind.Removed => Ar.Pr.Line.Kind.Removed,
        _ => Ar.Pr.Line.Kind.Context,
    };

    /// <summary>The sentence that names the line a comment would land on.</summary>
    public static string LineTarget(DiffLine line)
    {
        ArgumentNullException.ThrowIfNull(line);

        return Strings.Format(
            Ar.Pr.Line.Target.Line,
            NumberText.Format(LineNumberOf(line)),
            LineKindName(line.Kind));
    }

    /// <summary>
    /// The body of a suggestion: GitHub's own fenced block, which the pull request's page renders as a
    /// change the reader can apply. The fence is GitHub syntax, not text a person reads.
    /// </summary>
    public static string SuggestionBody(string replacement) =>
        "```suggestion\n" + (replacement ?? string.Empty).TrimEnd('\r', '\n') + "\n```";

    /// <summary>The question asked before a line comment is sent.</summary>
    public static string LineCommentQuestion(int line, string path) =>
        Strings.Format(Ar.Pr.Line.Comment.Confirm, NumberText.Format(line), Bidi.Isolate(path));

    /// <summary>The question asked before a suggestion is sent.</summary>
    public static string SuggestionQuestion(int line, string path) =>
        Strings.Format(Ar.Pr.Line.Suggest.Confirm, NumberText.Format(line), Bidi.Isolate(path));

    /// <summary>What happened to a line comment: the line and the file it landed on.</summary>
    public static string LineCommentSent(int line, string path) =>
        Strings.Format(Ar.Pr.Line.Comment.Sent, NumberText.Format(line), Bidi.Isolate(path));

    /// <summary>Why a line comment was not added.</summary>
    public static string LineCommentFailed(GitHubError error)
    {
        ArgumentNullException.ThrowIfNull(error);

        return Strings.Format(Ar.Pr.Line.Comment.Failed, ErrorText.Body(error));
    }

    /// <summary>What happened to a suggestion: the line and the file it landed on.</summary>
    public static string SuggestionSent(int line, string path) =>
        Strings.Format(Ar.Pr.Line.Suggest.Sent, NumberText.Format(line), Bidi.Isolate(path));

    /// <summary>Why a suggestion was not sent.</summary>
    public static string SuggestionFailed(GitHubError error)
    {
        ArgumentNullException.ThrowIfNull(error);

        return Strings.Format(Ar.Pr.Line.Suggest.Failed, ErrorText.Body(error));
    }

    // -----------------------------------------------------------------------------------------------
    // Review conversations
    // -----------------------------------------------------------------------------------------------

    /// <summary>Whether a conversation is resolved, still open, or outdated because the diff moved.</summary>
    public static string ThreadStateName(PullRequestReviewThread thread)
    {
        ArgumentNullException.ThrowIfNull(thread);

        if (thread.IsResolved)
        {
            return Ar.Pr.Threads.State.Resolved;
        }

        return thread.IsOutdated ? Ar.Pr.Threads.State.Outdated : Ar.Pr.Threads.State.Open;
    }

    /// <summary>The accessible name of one conversation row: where it is and whether it is resolved.</summary>
    public static string DescribeThread(int zeroBasedIndex, PullRequestReviewThread thread)
    {
        ArgumentNullException.ThrowIfNull(thread);

        var index = NumberText.Format(zeroBasedIndex + 1);

        return thread.HasLine
            ? Strings.Format(
                Ar.Pr.Threads.Row.WithLine,
                index,
                Bidi.Isolate(thread.Path),
                NumberText.Format(thread.Line),
                ThreadStateName(thread))
            : Strings.Format(Ar.Pr.Threads.Row.WithoutLine, index, Bidi.Isolate(thread.Path), ThreadStateName(thread));
    }

    /// <summary>
    /// Every comment of one conversation as one block: who and when on one line, then what was said. A
    /// conversation with no text says so instead of showing an empty pane.
    /// </summary>
    public static string ThreadBody(PullRequestReviewThread thread)
    {
        ArgumentNullException.ThrowIfNull(thread);

        if (thread.Comments.Count == 0)
        {
            return Ar.Pr.Threads.NoBody;
        }

        var builder = new StringBuilder();

        foreach (var comment in thread.Comments)
        {
            if (builder.Length > 0)
            {
                builder.Append('\n').Append('\n');
            }

            builder.Append(Strings.Format(
                Ar.Pr.Threads.Comment,
                Bidi.Isolate(comment.AuthorLogin),
                Bidi.Isolate(DateText.Format(comment.CreatedAt))));

            builder.Append('\n').Append(comment.Body);
        }

        return builder.ToString();
    }

    /// <summary>The element id the detail screen restores focus to for one review conversation.</summary>
    public static string ThreadFocusId(int zeroBasedIndex) => "thread:" + NumberText.Format(zeroBasedIndex);

    /// <summary>The label of the one button that flips a conversation's resolved state.</summary>
    public static string ResolveAction(PullRequestReviewThread thread)
    {
        ArgumentNullException.ThrowIfNull(thread);

        return thread.IsResolved ? Ar.Pr.Threads.Unresolve : Ar.Pr.Threads.Resolve;
    }

    /// <summary>What resolving or unresolving produced.</summary>
    public static string ThreadStateChanged(bool resolved) =>
        resolved ? Ar.Pr.Threads.Resolved : Ar.Pr.Threads.Unresolved;

    /// <summary>Why a conversation's state did not change.</summary>
    public static string ThreadFailed(GitHubError error)
    {
        ArgumentNullException.ThrowIfNull(error);

        return Strings.Format(Ar.Pr.Threads.Failed, ErrorText.Body(error));
    }

    // -----------------------------------------------------------------------------------------------
    // Reviewers
    // -----------------------------------------------------------------------------------------------

    /// <summary>One reviewer as a row or inside a sentence: a login, or a team with its own word.</summary>
    public static string DescribeReviewer(PullRequestReviewer reviewer)
    {
        ArgumentNullException.ThrowIfNull(reviewer);

        return reviewer.IsTeam
            ? Strings.Format(Ar.Pr.Reviewers.Team, Bidi.Isolate(reviewer.Name))
            : Bidi.Isolate(reviewer.Name);
    }

    /// <summary>Several reviewers as one Arabic list, joined by the catalog's own separator.</summary>
    public static string JoinReviewers(IEnumerable<PullRequestReviewer> reviewers)
    {
        ArgumentNullException.ThrowIfNull(reviewers);

        return string.Join(Ar.Common.List.Separator + " ", reviewers.Select(DescribeReviewer));
    }

    /// <summary>Who GitHub is asking for a review right now, or the sentence that says nobody is.</summary>
    public static string RequestedReviewersLine(IReadOnlyList<PullRequestReviewer> reviewers)
    {
        ArgumentNullException.ThrowIfNull(reviewers);

        return reviewers.Count == 0
            ? Ar.Pr.Reviewers.None
            : Strings.Format(Ar.Common.Label.Line, Ar.Pr.Reviewers.Current, JoinReviewers(reviewers));
    }

    /// <summary>The question asked before a review is requested: from whom, and on which pull request.</summary>
    public static string ReviewersQuestion(IReadOnlyList<PullRequestReviewer> reviewers, int number)
    {
        ArgumentNullException.ThrowIfNull(reviewers);

        return Strings.Format(Ar.Pr.Reviewers.Confirm.Question, JoinReviewers(reviewers), NumberText.Format(number));
    }

    /// <summary>What happened to the review request: who it was asked from.</summary>
    public static string ReviewersSent(IReadOnlyList<PullRequestReviewer> reviewers)
    {
        ArgumentNullException.ThrowIfNull(reviewers);

        return Strings.Format(Ar.Pr.Reviewers.Sent, JoinReviewers(reviewers));
    }

    /// <summary>Why a review was not requested.</summary>
    public static string ReviewersFailed(GitHubError error)
    {
        ArgumentNullException.ThrowIfNull(error);

        return Strings.Format(Ar.Pr.Reviewers.Failed, ErrorText.Body(error));
    }

    // -----------------------------------------------------------------------------------------------
    // The merge method, and the reasons GitHub refuses a merge
    // -----------------------------------------------------------------------------------------------

    /// <summary>The three merge methods in the order the chooser lists them.</summary>
    public static IReadOnlyList<PullRequestMergeMethod> MergeMethods { get; } = new[]
    {
        PullRequestMergeMethod.Merge,
        PullRequestMergeMethod.Squash,
        PullRequestMergeMethod.Rebase,
    };

    /// <summary>Why GitHub refused a merge, in one Arabic sentence.</summary>
    public static string RefusalLine(MergeRefusal refusal) => refusal switch
    {
        MergeRefusal.Protected => Ar.Pr.Merge.Refusal.Protected,
        MergeRefusal.MethodNotAllowed => Ar.Pr.Merge.Refusal.MethodNotAllowed,
        MergeRefusal.ReviewRequired => Ar.Pr.Merge.Refusal.ReviewRequired,
        MergeRefusal.ChecksRequired => Ar.Pr.Merge.Refusal.ChecksRequired,
        MergeRefusal.ConversationNotResolved => Ar.Pr.Merge.Refusal.Conversation,
        MergeRefusal.NotMergeable => Ar.Pr.Merge.Refusal.NotMergeable,
        MergeRefusal.HeadChanged => Ar.Pr.Merge.Refusal.HeadChanged,
        MergeRefusal.AlreadyMerged => Ar.Pr.Merge.Refusal.AlreadyMerged,
        _ => Ar.Pr.Merge.Refusal.Unknown,
    };

    /// <summary>
    /// The sentence a refused merge leaves on the screen: it did not happen, then the reason. GitHub's own
    /// message is classified and dropped, never printed.
    /// </summary>
    public static string MergeRefused(GitHubError error)
    {
        ArgumentNullException.ThrowIfNull(error);

        return Strings.Format(Ar.Pr.Merge.Failed, RefusalLine(MergeRefusals.Classify(error)));
    }
}
