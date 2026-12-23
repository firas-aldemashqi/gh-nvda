using System.Net;
using GhNvda.Contracts.Models;
using GhNvda.Services.Api;
using GhNvda.Services.Notifications;
using Xunit;

namespace GhNvda.Tests;

/// <summary>
/// The notification service against GitHub's documented endpoints: the list with its parameters, the two
/// writes that mark a notification read, and the failures classified the same way every other call is.
/// The HTTP handler is stubbed, so nothing here touches the network.
/// </summary>
public class NotificationServiceTests
{
    private const string OneNotification = """
    [
      {
        "id": "1",
        "repository": { "id": 1296269, "name": "Hello-World", "full_name": "octocat/Hello-World" },
        "subject": {
          "title": "Greetings",
          "url": "https://api.github.com/repos/octocat/Hello-World/issues/123",
          "latest_comment_url": "https://api.github.com/repos/octocat/Hello-World/issues/comments/123",
          "type": "Issue"
        },
        "reason": "subscribed",
        "unread": true,
        "updated_at": "2026-12-22T16:40:00Z",
        "last_read_at": "2026-12-21T16:40:00Z",
        "url": "https://api.github.com/notifications/threads/1",
        "subscription_url": "https://api.github.com/notifications/threads/1/subscription"
      }
    ]
    """;

    [Fact]
    public async Task TheUnreadListAsksForTheUnreadOnesAndNothingElse()
    {
        var (service, handler, _) = Create();

        handler.Reply(HttpStatusCode.OK, OneNotification);

        await service.GetNotificationsAsync(NotificationQuery.FirstPage(NotificationFilter.Unread), CancellationToken.None);

        var uri = handler.Requests[0].Uri.ToString();

        Assert.Equal(HttpMethod.Get, handler.Requests[0].Method);
        Assert.StartsWith("https://api.example.test/notifications?", uri, StringComparison.Ordinal);
        Assert.Contains("per_page=50", uri, StringComparison.Ordinal);
        Assert.Contains("page=1", uri, StringComparison.Ordinal);
        Assert.DoesNotContain("all=", uri, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheWholeInboxAsksForTheReadOnesToo()
    {
        var (service, handler, _) = Create();

        handler.Reply(HttpStatusCode.OK, "[]");

        await service.GetNotificationsAsync(NotificationQuery.FirstPage(NotificationFilter.All), CancellationToken.None);

        Assert.Contains("all=true", handler.Requests[0].Uri.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task APageSizeIsCappedAtTheDocumentedFifty()
    {
        var (service, handler, _) = Create();

        handler.Reply(HttpStatusCode.OK, "[]");

        await service.GetNotificationsAsync(new NotificationQuery(NotificationFilter.Unread, new PagedRequest(100)), CancellationToken.None);

        Assert.Contains("per_page=50", handler.Requests[0].Uri.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task ARowCarriesWhatGitHubSent()
    {
        var (service, handler, _) = Create();

        handler.Reply(HttpStatusCode.OK, OneNotification);

        var page = await service.GetNotificationsAsync(NotificationQuery.FirstPage(NotificationFilter.Unread), CancellationToken.None);
        var row = Assert.Single(page.Items);

        Assert.Equal("1", row.Id);
        Assert.Equal("subscribed", row.Reason);
        Assert.Equal("Greetings", row.SubjectTitle);
        Assert.Equal("octocat/Hello-World", row.RepositoryFullName);
        Assert.Equal("Issue", row.SubjectType);
        Assert.Equal("https://api.github.com/repos/octocat/Hello-World/issues/123", row.SubjectUrl);
        Assert.True(row.IsUnread);
        Assert.Equal(new DateTimeOffset(2026, 12, 22, 16, 40, 0, TimeSpan.Zero), row.UpdatedAt);
    }

    [Fact]
    public async Task AFullPageCarriesTheNextPageNumberAndAShortOneEndsTheList()
    {
        var (service, handler, _) = Create();

        handler
            .Reply(HttpStatusCode.OK, TwoNotifications)
            .Reply(HttpStatusCode.OK, OneNotification);

        var full = await service.GetNotificationsAsync(
            new NotificationQuery(NotificationFilter.Unread, new PagedRequest(2)),
            CancellationToken.None);

        var last = await service.GetNotificationsAsync(
            new NotificationQuery(NotificationFilter.Unread, new PagedRequest(2, full.NextCursor)),
            CancellationToken.None);

        Assert.Equal("2", full.NextCursor);
        Assert.Null(last.NextCursor);
        Assert.Contains("page=2", handler.Requests[1].Uri.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task MarkingOneReadPatchesItsThreadAndSendsNoBody()
    {
        var (service, handler, _) = Create();

        handler.Reply(HttpStatusCode.ResetContent);

        await service.MarkReadAsync("1", CancellationToken.None);

        var request = Assert.Single(handler.Requests);

        Assert.Equal(HttpMethod.Patch, request.Method);
        Assert.Equal("https://api.example.test/notifications/threads/1", request.Uri.ToString());
        Assert.True(string.IsNullOrEmpty(request.Body));
    }

    [Fact]
    public async Task MarkingEverythingReadPutsReadTrueAndLeavesTheTimestampOut()
    {
        var (service, handler, _) = Create();

        handler.Reply(HttpStatusCode.Accepted, """{"message":"Unread notifications cannot be marked as read"}""");

        await service.MarkAllReadAsync(CancellationToken.None);

        var request = Assert.Single(handler.Requests);

        Assert.Equal(HttpMethod.Put, request.Method);
        Assert.Equal("https://api.example.test/notifications", request.Uri.ToString());
        Assert.Contains("\"read\":true", request.Body!, StringComparison.Ordinal);

        // Sending last_read_at would leave anything newer than it unread, which is the opposite of the command.
        Assert.DoesNotContain("last_read_at", request.Body!, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AMissingScopeArrivesClassifiedAndIsWrittenToTheLog()
    {
        var (service, handler, logger) = Create();

        handler.Reply(HttpStatusCode.Forbidden, """{"message":"Resource not accessible by personal access token"}""", ("x-ratelimit-remaining", "4999"));

        var failure = await Assert.ThrowsAsync<GitHubException>(() => service.MarkReadAsync("1", CancellationToken.None));

        Assert.Equal(GitHubErrorKind.Permission, failure.Error.Kind);
        Assert.Contains("api.rest.send", logger.AllText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AnEmptyIdIsRefusedBeforeAnyRequestIsMade()
    {
        var (service, handler, _) = Create();

        await Assert.ThrowsAsync<ArgumentException>(() => service.MarkReadAsync("  ", CancellationToken.None));

        Assert.Empty(handler.Requests);
    }

    private const string TwoNotifications = """
    [
      {
        "id": "1",
        "repository": { "full_name": "octocat/Hello-World" },
        "subject": { "title": "Greetings", "url": "https://api.github.com/repos/octocat/Hello-World/issues/123", "type": "Issue" },
        "reason": "subscribed",
        "unread": true,
        "updated_at": "2026-12-22T16:40:00Z"
      },
      {
        "id": "2",
        "repository": { "full_name": "octocat/Hello-World" },
        "subject": { "title": "Review please", "url": "https://api.github.com/repos/octocat/Hello-World/pulls/9", "type": "PullRequest" },
        "reason": "review_requested",
        "unread": false,
        "updated_at": "2026-12-22T15:10:00Z"
      }
    ]
    """;

    private static (GitHubNotificationService Service, StubHttpMessageHandler Handler, FakeLogger Logger) Create()
    {
        var handler = new StubHttpMessageHandler();
        var logger = new FakeLogger();
        var clock = new MutableClock();
        var delay = new RecordingDelay(clock);

        var client = new GitHubApiClient(
            new StubTokenProvider(),
            new FakeRunner(logger),
            logger,
            new GitHubApiOptions { ApiBaseUrl = "https://api.example.test/" },
            handler,
            delay.Delay,
            clock.Read);

        return (new GitHubNotificationService(client), handler, logger);
    }
}
