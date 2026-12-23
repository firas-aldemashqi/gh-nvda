using System.Net;
using GhNvda.Contracts.Localization;
using GhNvda.Contracts.Models;
using GhNvda.Services.Notifications;
using Xunit;

namespace GhNvda.Tests;

/// <summary>
/// Everything the notification screen says, tested without a window: the row sentence, the four lines of
/// the selected notification, the Arabic names for GitHub's types and reasons, where opening a row leads,
/// and the content of the Windows notification it raises.
/// </summary>
public class NotificationScreensTests
{
    private static readonly DateTimeOffset When = new(2026, 12, 22, 19, 40, 0, TimeSpan.FromHours(3));

    private static NotificationSummary Summary(
        bool unread = true,
        string type = "Issue",
        string reason = "mention",
        string subjectUrl = "https://api.github.com/repos/octocat/Hello-World/issues/412") =>
        new("1", reason, "Issue title from GitHub", "octocat/Hello-World", When, unread, type, subjectUrl);

    [Fact]
    public void ARowSaysWhatItIsAboutItsTypeItsRepositoryWhenItArrivedAndItsState()
    {
        var text = NotificationText.DescribeRow(Summary());

        Assert.Contains("Issue title from GitHub", text, StringComparison.Ordinal);
        Assert.Contains(Ar.Notify.Type.Issue, text, StringComparison.Ordinal);
        Assert.Contains("octocat/Hello-World", text, StringComparison.Ordinal);
        Assert.Contains("2026", text, StringComparison.Ordinal);
        Assert.Contains(Ar.Notify.State.Unread, text, StringComparison.Ordinal);
    }

    [Fact]
    public void AReadRowSaysItIsReadInsteadOfUnread()
    {
        var text = NotificationText.DescribeRow(Summary(unread: false));

        Assert.Contains(Ar.Notify.State.Read, text, StringComparison.Ordinal);
        Assert.DoesNotContain(Ar.Notify.State.Unread, text, StringComparison.Ordinal);
    }

    [Fact]
    public void ARowNeverCarriesArabicIndicDigits()
    {
        var text = NotificationText.DescribeRow(Summary());

        foreach (var character in text)
        {
            Assert.False(character is >= '\u0660' and <= '\u0669', "Arabic-Indic digit in: " + text);
            Assert.False(character is >= '\u06F0' and <= '\u06F9', "Arabic-Indic digit in: " + text);
        }
    }

    [Fact]
    public void ARowKeepsTheLatinRepositoryAndTitleInTheirOwnOrder()
    {
        var text = NotificationText.DescribeRow(Summary());

        Assert.Contains(Bidi.LeftToRightIsolate + "octocat/Hello-World" + Bidi.PopDirectionalIsolate, text, StringComparison.Ordinal);
        Assert.Contains(Bidi.LeftToRightIsolate + "Issue title from GitHub" + Bidi.PopDirectionalIsolate, text, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Issue", "Issue")]
    [InlineData("PullRequest", "PullRequest")]
    [InlineData("Discussion", "Discussion")]
    [InlineData("Commit", "Commit")]
    [InlineData("Release", "Release")]
    [InlineData("CheckSuite", "CheckSuite")]
    [InlineData("WorkflowRun", "WorkflowRun")]
    [InlineData("RepositoryInvitation", "Invitation")]
    [InlineData("RepositoryVulnerabilityAlert", "SecurityAlert")]
    [InlineData("SomethingNew", "Unknown")]
    [InlineData("", "Unknown")]
    public void EveryTypeGitHubSendsIsNamedInArabicAndNothingElseIsInvented(string type, string expected)
    {
        var wanted = expected switch
        {
            "Issue" => Ar.Notify.Type.Issue,
            "PullRequest" => Ar.Notify.Type.PullRequest,
            "Discussion" => Ar.Notify.Type.Discussion,
            "Commit" => Ar.Notify.Type.Commit,
            "Release" => Ar.Notify.Type.Release,
            "CheckSuite" => Ar.Notify.Type.CheckSuite,
            "WorkflowRun" => Ar.Notify.Type.WorkflowRun,
            "Invitation" => Ar.Notify.Type.Invitation,
            "SecurityAlert" => Ar.Notify.Type.SecurityAlert,
            _ => Ar.Common.Unknown,
        };

        Assert.Equal(wanted, NotificationText.TypeName(type));
    }

    [Theory]
    [InlineData("agent_session_finished")]
    [InlineData("approval_requested")]
    [InlineData("assign")]
    [InlineData("author")]
    [InlineData("ci_activity")]
    [InlineData("comment")]
    [InlineData("invitation")]
    [InlineData("manual")]
    [InlineData("member_feature_requested")]
    [InlineData("mention")]
    [InlineData("review_requested")]
    [InlineData("security_advisory_credit")]
    [InlineData("security_alert")]
    [InlineData("state_change")]
    [InlineData("subscribed")]
    [InlineData("team_mention")]
    public void EveryReasonGitHubDocumentsHasItsOwnArabicSentence(string reason)
    {
        var sentence = NotificationText.ReasonName(reason);

        Assert.NotEqual(Ar.Notify.Reason.Unknown, sentence);
        Assert.DoesNotContain(reason, sentence, StringComparison.Ordinal);
    }

    [Fact]
    public void AnUndocumentedReasonSaysItWasNotExplainedInsteadOfShowingEnglish()
    {
        Assert.Equal(Ar.Notify.Reason.Unknown, NotificationText.ReasonName("something_else"));
        Assert.Equal(Ar.Notify.Reason.Unknown, NotificationText.ReasonName(null));
    }

    [Fact]
    public void TheSelectedNotificationIsFourLabelledLines()
    {
        var lines = NotificationText.DetailLines(Summary());

        Assert.Equal(4, lines.Count);
        Assert.Contains("Issue title from GitHub", lines[0], StringComparison.Ordinal);
        Assert.Contains("octocat/Hello-World", lines[1], StringComparison.Ordinal);
        Assert.Contains(Ar.Notify.Type.Issue, lines[1], StringComparison.Ordinal);
        Assert.Equal(Ar.Notify.Detail.Unread, lines[2]);
        Assert.Equal(NotificationText.ReasonName("mention"), lines[3]);
    }

    [Fact]
    public void TheStateLineChangesWhenTheNotificationIsRead()
    {
        Assert.Equal(Ar.Notify.Detail.Unread, NotificationText.StateLine(Summary(unread: true)));
        Assert.Equal(Ar.Notify.Detail.Read, NotificationText.StateLine(Summary(unread: false)));
    }

    [Fact]
    public void TheFocusIdRoundTripsTheNotificationId()
    {
        Assert.Equal("notify:1", NotificationText.FocusId("1"));
    }

    [Fact]
    public void AnIssueNotificationOpensInsideTheApp()
    {
        var target = NotificationTargets.Resolve(Summary());

        Assert.Equal(NotificationTargetKind.Issue, target.Kind);
        Assert.Equal("octocat", target.Owner);
        Assert.Equal("Hello-World", target.Name);
        Assert.Equal(412, target.Number);
    }

    [Fact]
    public void APullRequestOpensOnGitHubWithTheDocumentedWebPath()
    {
        var target = NotificationTargets.Resolve(Summary(
            type: "PullRequest",
            subjectUrl: "https://api.github.com/repos/octocat/Hello-World/pulls/9"));

        Assert.Equal(NotificationTargetKind.Web, target.Kind);
        Assert.Equal("https://github.com/octocat/Hello-World/pull/9", target.Url);
    }

    [Fact]
    public void ACommitOpensOnGitHubAtItsHash()
    {
        var target = NotificationTargets.Resolve(Summary(
            type: "Commit",
            subjectUrl: "https://api.github.com/repos/octocat/Hello-World/commits/6dcb09b5b57875f334f61aebed695e2e4193db5e"));

        Assert.Equal("https://github.com/octocat/Hello-World/commit/6dcb09b5b57875f334f61aebed695e2e4193db5e", target.Url);
    }

    [Fact]
    public void AReleaseOpensTheReleasesPageBecauseThePayloadHasNoTag()
    {
        var target = NotificationTargets.Resolve(Summary(
            type: "Release",
            subjectUrl: "https://api.github.com/repos/octocat/Hello-World/releases/1234567"));

        Assert.Equal("https://github.com/octocat/Hello-World/releases", target.Url);
    }

    [Fact]
    public void AnythingElseOpensTheRepositoryItself()
    {
        var target = NotificationTargets.Resolve(Summary(
            type: "RepositoryVulnerabilityAlert",
            subjectUrl: "https://api.github.com/repos/octocat/Hello-World/vulnerability-alerts/42"));

        Assert.Equal(NotificationTargetKind.Web, target.Kind);
        Assert.Equal("https://github.com/octocat/Hello-World", target.Url);
    }

    [Fact]
    public void ANotificationWithNoRepositoryOpensNothing()
    {
        var target = NotificationTargets.Resolve(new NotificationSummary("1", "mention", "Title", string.Empty, When, true, "Issue", null));

        Assert.Equal(NotificationTargetKind.None, target.Kind);
        Assert.Empty(target.Url);
    }

    [Fact]
    public void AnAddressFromAnotherRepositoryFallsBackToThisOnesPage()
    {
        var target = NotificationTargets.Resolve(Summary(subjectUrl: "https://api.github.com/repos/someone/else/issues/7"));

        Assert.Equal(NotificationTargetKind.Web, target.Kind);
        Assert.Equal("https://github.com/octocat/Hello-World", target.Url);
    }

    [Fact]
    public void TheToastCarriesThreeLinesAndTheNotificationId()
    {
        var xml = NotificationToast.BuildXml(Summary());

        Assert.Contains("notify=1", xml, StringComparison.Ordinal);
        Assert.Contains("ToastGeneric", xml, StringComparison.Ordinal);
        Assert.Contains("Issue title from GitHub", xml, StringComparison.Ordinal);
        Assert.Contains("octocat/Hello-World", xml, StringComparison.Ordinal);
        Assert.Equal(3, Count(xml, "<text"));
    }

    [Fact]
    public void TheToastIsXmlSoATitleWithMarkupCannotBreakIt()
    {
        var summary = Summary() with { SubjectTitle = "Fix <b>this</b> & that" };
        var xml = NotificationToast.BuildXml(summary);

        Assert.Contains("&lt;b&gt;", xml, StringComparison.Ordinal);
        Assert.Contains("&amp;", xml, StringComparison.Ordinal);
        Assert.DoesNotContain("<b>", xml, StringComparison.Ordinal);
    }

    [Fact]
    public void TheToastIdIsReadBackAndAnotherApplicationsToastIsIgnored()
    {
        Assert.Equal("412", NotificationToast.ReadId(NotificationToast.LaunchArgument("412")));
        Assert.Equal("412", NotificationToast.ReadId("action=view&notify=412"));
        Assert.Null(NotificationToast.ReadId("action=view"));
        Assert.Null(NotificationToast.ReadId(string.Empty));
        Assert.Null(NotificationToast.ReadId(null));
    }

    [Fact]
    public void TheToastIsShownUnderTheIdentityTheInstallerRegisters()
    {
        Assert.Equal("GhNvda.GitHub.Client", NotificationToast.AppUserModelId);
    }

    private static int Count(string text, string token)
    {
        var count = 0;
        var index = 0;

        while ((index = text.IndexOf(token, index, StringComparison.Ordinal)) >= 0)
        {
            count++;
            index += token.Length;
        }

        return count;
    }
}
