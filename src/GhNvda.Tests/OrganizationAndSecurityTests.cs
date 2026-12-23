using GhNvda.Contracts.Localization;
using GhNvda.Contracts.Models;
using GhNvda.Services.Notifications;
using GhNvda.Services.Organizations;
using GhNvda.Services.Sample;
using GhNvda.Services.Security;
using Xunit;

namespace GhNvda.Tests;

/// <summary>
/// What the organization and security screens say, and which notifications each filter keeps, tested
/// without a window. The severities and states arrive from GitHub as English words, so the tests check
/// that each one becomes Arabic and that a word GitHub never documented is reported as unknown instead of
/// being shown as it arrived.
/// </summary>
public class OrganizationAndSecurityTests
{
    private static readonly DateTimeOffset When = new(2026, 12, 22, 19, 40, 0, TimeSpan.FromHours(3));

    [Fact]
    public void AnOrganizationRowSaysItsLoginAndWhatItWroteAboutItself()
    {
        var text = OrganizationText.DescribeRow(new OrganizationSummary(301, "sham-collective", "مجموعة أدوات"));

        Assert.Contains("sham-collective", text, StringComparison.Ordinal);
        Assert.Contains("مجموعة أدوات", text, StringComparison.Ordinal);
    }

    [Fact]
    public void AnOrganizationWithoutADescriptionSaysSoInsteadOfShowingNothing()
    {
        var text = OrganizationText.DescribeRow(new OrganizationSummary(301, "sham-collective", null));

        Assert.Contains(Ar.Org.NoDescription, text, StringComparison.Ordinal);
    }

    [Fact]
    public void TheFactsOfAnOrganizationAreOneLabelledLineEach()
    {
        var lines = OrganizationText.DetailLines(new OrganizationDetail(
            "sham-collective",
            "المجموعة",
            null,
            null,
            "دمشق",
            12,
            7,
            When,
            false));

        Assert.NotEmpty(lines);
        Assert.Contains(lines, line => line.Contains(Ar.Org.Detail.Location, StringComparison.Ordinal));
        Assert.Contains(lines, line => line.Contains(Ar.Org.NoDescription, StringComparison.Ordinal));
        Assert.Contains(lines, line => line.Contains(Ar.Org.Unknown, StringComparison.Ordinal));
        Assert.Contains(lines, line => string.Equals(line, Ar.Org.Detail.NotVerified, StringComparison.Ordinal));
        Assert.All(lines, line => Assert.DoesNotContain("12.0", line, StringComparison.Ordinal));
    }

    [Fact]
    public void EverySecurityStateGitHubReportsIsNamedInArabicAndNothingElseIsInvented()
    {
        Assert.Equal(Ar.Security.State.Open, SecurityText.StateName(SecurityAlertState.Open));
        Assert.Equal(Ar.Security.State.Dismissed, SecurityText.StateName(SecurityAlertState.Dismissed));
        Assert.Equal(Ar.Security.State.Fixed, SecurityText.StateName(SecurityAlertState.Fixed));
        Assert.Equal(Ar.Security.State.AutoDismissed, SecurityText.StateName(SecurityAlertState.AutoDismissed));
        Assert.Equal(Ar.Security.State.Resolved, SecurityText.StateName(SecurityAlertState.Resolved));
        Assert.Equal(Ar.Security.State.Closed, SecurityText.StateName(SecurityAlertState.Closed));
        Assert.Equal(Ar.Common.Unknown, SecurityText.StateName(SecurityAlertState.Unknown));
    }

    [Fact]
    public void EverySeverityIsNamedInArabicAndASecretAlertSaysGitHubSentNone()
    {
        Assert.Equal(Ar.Security.Severity.Critical, SecurityText.SeverityName("critical"));
        Assert.Equal(Ar.Security.Severity.High, SecurityText.SeverityName("high"));
        Assert.Equal(Ar.Security.Severity.Medium, SecurityText.SeverityName("medium"));
        Assert.Equal(Ar.Security.Severity.Low, SecurityText.SeverityName("low"));
        Assert.Equal(Ar.Security.Severity.Error, SecurityText.SeverityName("error"));
        Assert.Equal(Ar.Security.Severity.None, SecurityText.SeverityName(string.Empty));
        Assert.Equal(Ar.Security.Severity.None, SecurityText.SeverityName(null));
    }

    [Fact]
    public void AnAlertRowCarriesItsKindItsNumberWhatItIsItsSeverityAndItsState()
    {
        var alert = new SecurityAlert(
            SecurityAlertKind.Dependabot,
            4,
            "ثغرة في قراءة الملفات",
            "sharpzip، nuget",
            "high",
            SecurityAlertState.Open,
            When,
            "https://github.com/firas/qalam/security/dependabot/4");

        var text = SecurityText.DescribeRow(alert);

        Assert.Contains(Ar.Security.Kind.Dependabot, text, StringComparison.Ordinal);
        Assert.Contains("4", text, StringComparison.Ordinal);
        Assert.Contains("ثغرة في قراءة الملفات", text, StringComparison.Ordinal);
        Assert.Contains(Ar.Security.Severity.High, text, StringComparison.Ordinal);
        Assert.Contains(Ar.Security.State.Open, text, StringComparison.Ordinal);
    }

    [Fact]
    public void TheDetailsOfAnAlertAreOneLinePerFact()
    {
        var alert = new SecurityAlert(
            SecurityAlertKind.CodeScanning,
            7,
            "كتابة ملف",
            "cs/path-injection، src/x.cs، 42، CodeQL",
            "high",
            SecurityAlertState.Open,
            When,
            "https://github.com/firas/qalam/security/code-scanning/7");

        var lines = SecurityText.DetailLines(alert);

        Assert.Contains(lines, line => line.Contains(Ar.Security.Detail.Where, StringComparison.Ordinal));
        Assert.Contains(lines, line => line.Contains(Ar.Security.Detail.Severity, StringComparison.Ordinal));
        Assert.Contains(lines, line => line.Contains(Ar.Security.Detail.State, StringComparison.Ordinal));
    }

    [Fact]
    public void AnAlertFocusIdIsStableAndCarriesItsKind()
    {
        Assert.Equal("alert:dependabot:4", SecurityText.FocusId(SecurityAlertKind.Dependabot, 4));
        Assert.Equal("alert:code:7", SecurityText.FocusId(SecurityAlertKind.CodeScanning, 7));
        Assert.Equal("alert:secret:3", SecurityText.FocusId(SecurityAlertKind.SecretScanning, 3));
    }

    [Fact]
    public void TheReasonFiltersKeepOnlyTheirOwnReasons()
    {
        Assert.True(NotificationFilters.Matches(NotificationFilter.Mentions, "mention"));
        Assert.True(NotificationFilters.Matches(NotificationFilter.Mentions, "team_mention"));
        Assert.False(NotificationFilters.Matches(NotificationFilter.Mentions, "assign"));
        Assert.True(NotificationFilters.Matches(NotificationFilter.Assigned, "assign"));
        Assert.True(NotificationFilters.Matches(NotificationFilter.ReviewRequested, "review_requested"));
        Assert.False(NotificationFilters.Matches(NotificationFilter.ReviewRequested, "comment"));
    }

    [Fact]
    public void TheFiltersGitHubAnswersItselfKeepEveryRow()
    {
        foreach (var filter in new[]
                 {
                     NotificationFilter.Unread,
                     NotificationFilter.All,
                     NotificationFilter.Participating,
                     NotificationFilter.Done,
                 })
        {
            Assert.False(NotificationFilters.IsNarrowedHere(filter));
            Assert.True(NotificationFilters.Matches(filter, "anything"));
            Assert.True(NotificationFilters.Matches(filter, null));
        }
    }

    [Fact]
    public async Task TheSampleSessionAnswersTheThreeAlertLists()
    {
        var service = new SampleSecurity();

        foreach (var kind in new[]
                 {
                     SecurityAlertKind.Dependabot,
                     SecurityAlertKind.CodeScanning,
                     SecurityAlertKind.SecretScanning,
                 })
        {
            var page = await service.GetAlertsAsync("firas", "qalam", SecurityQuery.FirstPage(kind), CancellationToken.None);

            Assert.NotEmpty(page.Items);
            Assert.All(page.Items, alert => Assert.Equal(kind, alert.Kind));
            Assert.All(page.Items, alert => Assert.Equal(SecurityAlertState.Open, alert.State));
        }
    }

    [Fact]
    public async Task TheSampleSessionAnswersTheOrganizationListAndOneOrganization()
    {
        var service = new SampleOrganizations();

        var page = await service.GetOrganizationsAsync(PagedRequest.First, CancellationToken.None);
        Assert.True(page.Items.Count >= 3, "organizations: " + page.Items.Count);

        var detail = await service.GetOrganizationAsync(page.Items[0].Login, CancellationToken.None);
        Assert.NotNull(detail);
        Assert.False(string.IsNullOrWhiteSpace(detail!.Login));

        var repositories = await service.GetRepositoriesAsync(page.Items[0].Login, PagedRequest.First, CancellationToken.None);
        Assert.NotEmpty(repositories.Items);
    }

    [Fact]
    public async Task TheSampleInboxNarrowsToAMentionAndHasNoDoneRows()
    {
        var service = new SampleNotifications();

        var mentions = await service.GetNotificationsAsync(NotificationQuery.FirstPage(NotificationFilter.Mentions), CancellationToken.None);
        Assert.NotEmpty(mentions.Items);
        Assert.All(mentions.Items, row => Assert.Equal("mention", row.Reason));

        var done = await service.GetNotificationsAsync(NotificationQuery.FirstPage(NotificationFilter.Done), CancellationToken.None);
        Assert.Empty(done.Items);
    }
}
