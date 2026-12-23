using GhNvda.Contracts.Localization;
using GhNvda.Services.Social;
using Xunit;

namespace GhNvda.Tests;

/// <summary>
/// The sentences the starring, watching and following screens show. They are built in the services layer
/// precisely so they can be checked here, on a machine with no window and no screen reader: a row must
/// announce the state it holds, its help text must name the one action it performs, and the sentence
/// after a toggle must be built from the state GitHub reported.
/// </summary>
public class SocialScreenTests
{
    private static readonly RepositoryEngagement Starred =
        new("octocat", "hello-world", "octocat", true, 81, WatchReason.AllActivity, AccountKind.User, "octocat");

    private static readonly RepositoryEngagement NotStarred =
        new("octocat", "hello-world", "someone", false, 80, WatchReason.Participating, AccountKind.User, "octocat");

    [Fact]
    public void TheStarRow_AnnouncesTheStateAndNotOnlyTheAction()
    {
        var starred = Bidi.Strip(SocialText.StarRow(Starred));
        var notStarred = Bidi.Strip(SocialText.StarRow(NotStarred));

        Assert.Contains("octocat/hello-world", starred, StringComparison.Ordinal);
        Assert.EndsWith(Ar.Social.Star.On, starred, StringComparison.Ordinal);
        Assert.EndsWith(Ar.Social.Star.Off, notStarred, StringComparison.Ordinal);
        Assert.NotEqual(starred, notStarred);

        // The action lives in the help text, which is what a reader hears after the name.
        Assert.Equal(Ar.Social.Star.Remove, SocialText.StarAction(Starred));
        Assert.Equal(Ar.Social.Star.Add, SocialText.StarAction(NotStarred));
    }

    [Fact]
    public void TheStarRow_IsolatesTheRepositoryName()
    {
        var row = SocialText.StarRow(Starred);

        Assert.Contains(Bidi.LeftToRightIsolate.ToString(), row, StringComparison.Ordinal);
        Assert.Contains("octocat/hello-world", Bidi.Strip(row), StringComparison.Ordinal);
    }

    [Fact]
    public void TheStarAnnouncement_SaysWhatTheToggleDidInOneSentence()
    {
        var added = Bidi.Strip(SocialText.StarDone(Starred));
        var removed = Bidi.Strip(SocialText.StarDone(NotStarred));

        Assert.Equal("أضفت نجمة إلى octocat/hello-world", added);
        Assert.Equal("أزلت النجمة من octocat/hello-world", removed);
    }

    [Fact]
    public void TheWatchAnnouncement_SaysWhichReasonIsNowInForce()
    {
        var all = Bidi.Strip(SocialText.WatchDone(Starred with { Watch = WatchReason.AllActivity }));
        var ignored = Bidi.Strip(SocialText.WatchDone(Starred with { Watch = WatchReason.Ignore }));
        var participating = Bidi.Strip(SocialText.WatchDone(Starred with { Watch = WatchReason.Participating }));

        Assert.Contains("بكل النشاط", all, StringComparison.Ordinal);
        Assert.Contains("تجاهلت", ignored, StringComparison.Ordinal);
        Assert.Contains("أوقفت مراقبة", participating, StringComparison.Ordinal);

        Assert.NotEqual(all, ignored);
        Assert.NotEqual(ignored, participating);
    }

    [Fact]
    public void EveryWatchReasonHasItsOwnNameAndTheUnknownOneIsNotARawToken()
    {
        var names = new[]
        {
            SocialText.WatchReasonName(WatchReason.AllActivity),
            SocialText.WatchReasonName(WatchReason.Participating),
            SocialText.WatchReasonName(WatchReason.Ignore),
            SocialText.WatchReasonName(WatchReason.Unknown),
        };

        Assert.Equal(4, names.Distinct(StringComparer.Ordinal).Count());

        foreach (var name in names)
        {
            Assert.DoesNotContain("SUBSCRIBED", name, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("IGNORED", name, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public void TheFollowRow_CarriesTheStateAndTheHelpTextCarriesTheAction()
    {
        var following = new UserEngagement("hubot", true, 43, 7);
        var notFollowing = new UserEngagement("hubot", false, 42, 7);

        Assert.EndsWith(Ar.Social.Follow.On, Bidi.Strip(SocialText.FollowRow(following)), StringComparison.Ordinal);
        Assert.EndsWith(Ar.Social.Follow.Off, Bidi.Strip(SocialText.FollowRow(notFollowing)), StringComparison.Ordinal);

        Assert.Equal(Ar.Social.Follow.Remove, SocialText.FollowAction(following));
        Assert.Equal(Ar.Social.Follow.Add, SocialText.FollowAction(notFollowing));

        Assert.Equal("تابعت hubot", Bidi.Strip(SocialText.FollowDone(following)));
        Assert.Equal("أوقفت متابعة hubot", Bidi.Strip(SocialText.FollowDone(notFollowing)));
    }

    [Fact]
    public void TheFollowRowIsNotOfferedForAnOrganizationOrForTheReadersOwnAccount()
    {
        var organization = NotStarred with { OwnerKind = AccountKind.Organization };
        var own = NotStarred with { ViewerLogin = "octocat", OwnerLogin = "octocat" };

        Assert.False(organization.CanFollow);
        Assert.Equal(Ar.Social.Repository.Organization, SocialText.FollowUnavailable(organization));

        Assert.False(own.CanFollow);
        Assert.Equal(Ar.Social.Repository.Self, SocialText.FollowUnavailable(own));

        Assert.True(NotStarred.CanFollow);
        Assert.Equal(string.Empty, SocialText.FollowUnavailable(NotStarred));
    }

    [Fact]
    public void TheMetadataBlock_NamesTheOwnerTheStarCountAndTheWatchReason()
    {
        var lines = SocialText.MetadataLines(NotStarred, new UserEngagement("octocat", true, 12, 3));

        Assert.Equal(5, lines.Count);
        Assert.StartsWith(Ar.Social.Repository.Owner, lines[0], StringComparison.Ordinal);
        Assert.StartsWith(Ar.Social.Repository.Stars, lines[1], StringComparison.Ordinal);
        Assert.StartsWith(Ar.Social.Repository.Watch, lines[2], StringComparison.Ordinal);
        Assert.StartsWith(Ar.Social.Repository.Followers, lines[3], StringComparison.Ordinal);
        Assert.StartsWith(Ar.Social.Repository.Following, lines[4], StringComparison.Ordinal);

        // The owner login is a Latin value inside an Arabic line: it is isolated, and the line still
        // holds every character of it.
        Assert.Contains(Bidi.LeftToRightIsolate.ToString(), lines[0], StringComparison.Ordinal);
        Assert.Contains("octocat", Bidi.Strip(lines[0]), StringComparison.Ordinal);
    }

    [Fact]
    public void TheMetadataBlock_SaysWhyThereIsNoFollowRowInsteadOfLeavingItOut()
    {
        var organization = SocialText.MetadataLines(NotStarred with { OwnerKind = AccountKind.Organization }, null);

        Assert.Equal(4, organization.Count);
        Assert.Equal(Ar.Social.Repository.Organization, organization[3]);
    }

    [Fact]
    public void TheStarredRow_NamesTheRepositoryItsVisibilityItsStarsAndTheStarDate()
    {
        var repository = new StarredRepository(
            1296269,
            "octocat",
            "hello-world",
            "first",
            false,
            80,
            new DateTimeOffset(2026, 12, 21, 10, 0, 0, TimeSpan.FromHours(3)));

        var row = Bidi.Strip(SocialText.DescribeStarred(repository));

        Assert.Contains("octocat/hello-world", row, StringComparison.Ordinal);
        Assert.Contains(Ar.Repo.List.Visibility.Public, row, StringComparison.Ordinal);
        Assert.Contains("80", row, StringComparison.Ordinal);
        Assert.Contains("2026", row, StringComparison.Ordinal);

        // Latin digits only: the whole app formats numbers through one culture.
        foreach (var character in row)
        {
            Assert.False(character is >= '\u0660' and <= '\u0669', "an Arabic-Indic digit reached a row");
        }
    }

    [Fact]
    public void AStarredRowWithoutAStarDate_SaysSoInsteadOfLeavingAGap()
    {
        var repository = new StarredRepository(1, "octocat", "hello", null, true, 0, null);

        Assert.Contains(Ar.Common.Unknown, Bidi.Strip(SocialText.DescribeStarred(repository)), StringComparison.Ordinal);
    }

    [Fact]
    public void EveryFocusIdIsUniquePerRow()
    {
        var first = new StarredRepository(1, "octocat", "one", null, false, 0, null);
        var second = new StarredRepository(2, "octocat", "two", null, false, 0, null);

        Assert.NotEqual(SocialText.StarredFocusId(first), SocialText.StarredFocusId(second));
        Assert.StartsWith("starred:", SocialText.StarredFocusId(first), StringComparison.Ordinal);
    }

    [Fact]
    public void TheFollowRefusal_NamesTheAccountAndIsArabic()
    {
        var sentence = Bidi.Strip(SocialText.FollowRefused("hubot"));

        Assert.Contains("hubot", sentence, StringComparison.Ordinal);
        Assert.Contains("GitHub", sentence, StringComparison.Ordinal);
        Assert.DoesNotContain("403", sentence, StringComparison.Ordinal);
    }
}
