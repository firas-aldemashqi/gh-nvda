using GhNvda.Contracts.Formatting;
using GhNvda.Contracts.Localization;

namespace GhNvda.Services.Social;

/// <summary>
/// Every Arabic sentence the starring, watching and following screens show, built in one place so it can
/// be tested without a window and so a row, its help text and the announcement after a toggle cannot
/// drift apart.
///
/// Three rules shape all of it:
///   a row's accessible name carries the current state, and its help text carries the action, so a
///   reader who tabs to a toggle hears what the state is before hearing what pressing it would do;
///   a toggle that succeeded says in one sentence what it did, and the sentence is built from the state
///   the server reported afterwards, never from what the app asked for;
///   a repository name, a login and a date are GitHub's data, so each one is isolated with
///   <see cref="Bidi.Isolate"/> before it enters an Arabic sentence and is never translated.
/// </summary>
public static class SocialText
{
    /// <summary>The accessible name of the star toggle: what it acts on, then the state it holds.</summary>
    public static string StarRow(RepositoryEngagement engagement)
    {
        ArgumentNullException.ThrowIfNull(engagement);

        return Strings.Format(
            Ar.Social.Star.Row,
            Bidi.Isolate(engagement.FullName),
            engagement.Starred ? Ar.Social.Star.On : Ar.Social.Star.Off);
    }

    /// <summary>The help text of the star toggle: the one action pressing it performs.</summary>
    public static string StarAction(RepositoryEngagement engagement)
    {
        ArgumentNullException.ThrowIfNull(engagement);

        return engagement.Starred ? Ar.Social.Star.Remove : Ar.Social.Star.Add;
    }

    /// <summary>The sentence announced after a star toggle, from the state GitHub reported.</summary>
    public static string StarDone(RepositoryEngagement engagement)
    {
        ArgumentNullException.ThrowIfNull(engagement);

        var name = Bidi.Isolate(engagement.FullName);

        return engagement.Starred
            ? Strings.Format(Ar.Social.Star.Added, name)
            : Strings.Format(Ar.Social.Star.Removed, name);
    }

    /// <summary>The one Arabic name of a watch reason. It is also the radio button's accessible name.</summary>
    public static string WatchReasonName(WatchReason reason) => reason switch
    {
        WatchReason.AllActivity => Ar.Social.Watch.All,
        WatchReason.Participating => Ar.Social.Watch.Participating,
        WatchReason.Ignore => Ar.Social.Watch.Ignore,
        _ => Ar.Social.Watch.Unknown,
    };

    /// <summary>The sentence announced after the watch reason changed, from the state GitHub reported.</summary>
    public static string WatchDone(RepositoryEngagement engagement)
    {
        ArgumentNullException.ThrowIfNull(engagement);

        var name = Bidi.Isolate(engagement.FullName);

        return engagement.Watch switch
        {
            WatchReason.AllActivity => Strings.Format(Ar.Social.Watch.Done.All, name),
            WatchReason.Ignore => Strings.Format(Ar.Social.Watch.Done.Ignore, name),
            _ => Strings.Format(Ar.Social.Watch.Done.Participating, name),
        };
    }

    /// <summary>The accessible name of the follow toggle: the account, then the state it holds.</summary>
    public static string FollowRow(UserEngagement engagement)
    {
        ArgumentNullException.ThrowIfNull(engagement);

        return Strings.Format(
            Ar.Social.Follow.Row,
            Bidi.Isolate(engagement.Login),
            engagement.Following ? Ar.Social.Follow.On : Ar.Social.Follow.Off);
    }

    /// <summary>The help text of the follow toggle: the one action pressing it performs.</summary>
    public static string FollowAction(UserEngagement engagement)
    {
        ArgumentNullException.ThrowIfNull(engagement);

        return engagement.Following ? Ar.Social.Follow.Remove : Ar.Social.Follow.Add;
    }

    /// <summary>The sentence announced after a follow toggle, from the state GitHub reported.</summary>
    public static string FollowDone(UserEngagement engagement)
    {
        ArgumentNullException.ThrowIfNull(engagement);

        var login = Bidi.Isolate(engagement.Login);

        return engagement.Following
            ? Strings.Format(Ar.Social.Follow.Followed, login)
            : Strings.Format(Ar.Social.Follow.Unfollowed, login);
    }

    /// <summary>
    /// Why the follow row is not offered for this repository's owner: the owner is an organization, or
    /// it is the reader's own account. An empty string means the row is offered.
    /// </summary>
    public static string FollowUnavailable(RepositoryEngagement engagement)
    {
        ArgumentNullException.ThrowIfNull(engagement);

        if (engagement.IsOwnRepository)
        {
            return Ar.Social.Repository.Self;
        }

        return engagement.OwnerKind == AccountKind.User ? string.Empty : Ar.Social.Repository.Organization;
    }

    /// <summary>
    /// The metadata block of the repository screen: the owner, the star count and the current watch
    /// reason, one fact per line so a reader can step through them, and the follow relation when the
    /// owner is a user account.
    /// </summary>
    public static IReadOnlyList<string> MetadataLines(RepositoryEngagement engagement, UserEngagement? owner)
    {
        ArgumentNullException.ThrowIfNull(engagement);

        var lines = new List<string>
        {
            Label(Ar.Social.Repository.Owner, Bidi.Isolate(engagement.OwnerLogin)),
            Label(Ar.Social.Repository.Stars, NumberText.Format(engagement.StarCount)),
            Label(Ar.Social.Repository.Watch, WatchReasonName(engagement.Watch)),
        };

        var unavailable = FollowUnavailable(engagement);

        if (unavailable.Length > 0)
        {
            lines.Add(unavailable);
        }
        else if (owner is not null)
        {
            lines.Add(Label(Ar.Social.Repository.Followers, NumberText.Format(owner.Followers)));
            lines.Add(Label(Ar.Social.Repository.Following, NumberText.Format(owner.FollowingCount)));
        }

        return lines;
    }

    /// <summary>The accessible name of one starred repository row.</summary>
    public static string DescribeStarred(StarredRepository repository)
    {
        ArgumentNullException.ThrowIfNull(repository);

        var visibility = repository.IsPrivate
            ? Ar.Repo.List.Visibility.Private
            : Ar.Repo.List.Visibility.Public;

        var starredAt = repository.StarredAt is { } when
            ? Bidi.Isolate(DateText.FormatDate(when))
            : Ar.Common.Unknown;

        return Strings.Format(
            Ar.Social.Starred.Item,
            Bidi.Isolate(repository.FullName),
            visibility,
            NumberText.Format(repository.StarCount),
            starredAt);
    }

    /// <summary>The element id a screen restores focus to for one starred repository.</summary>
    public static string StarredFocusId(StarredRepository repository)
    {
        ArgumentNullException.ThrowIfNull(repository);
        return "starred:" + NumberText.Format(repository.Id);
    }

    /// <summary>
    /// The sentence a follow that GitHub refused for lack of a scope is reported with. A 403 on this
    /// endpoint is usually the token not carrying the follow scope, and the generic permission sentence
    /// would send the reader looking at the repository instead of at their sign-in.
    /// </summary>
    public static string FollowRefused(string login) =>
        Strings.Format(Ar.Social.Follow.Permission, Bidi.Isolate(login));

    private static string Label(string label, string value) => Strings.Format(Ar.Common.Label.Line, label, value);
}
