using System.Net;
using System.Text.Json.Serialization;
using GhNvda.Contracts.Abstractions;
using GhNvda.Contracts.Formatting;
using GhNvda.Contracts.Models;

namespace GhNvda.Services.Notifications;

/// <summary>
/// Notifications through GitHub's REST endpoints. This is the one part of the app GraphQL does not
/// cover: the notification inbox has no GraphQL equivalent, so it is REST, and every field and address
/// below is quoted from GitHub's own page for it.
///
/// https://docs.github.com/en/rest/activity/notifications
///   GET    /notifications                    the list; "all" includes read ones, "per_page" is capped at 50
///   PATCH  /notifications/threads/{thread_id} marks one thread read, answers 205 with no body
///   PUT    /notifications                    marks every notification read, answers 202 or 205
///
/// What the payload carries, from the same page's example response: <c>id</c> (a string),
/// <c>unread</c>, <c>reason</c>, <c>updated_at</c>, <c>subject { title, url, type }</c> and
/// <c>repository { full_name }</c>. The set of <c>subject.type</c> values is not documented, so the value
/// travels through untouched and the Arabic name is chosen by <see cref="NotificationText"/>.
/// </summary>
public sealed class GitHubNotificationService : INotificationService
{
    /// <summary>The documented ceiling for this endpoint: "per_page", maximum 50.</summary>
    private const int MaxPageSize = 50;

    private const string ListPath = "notifications";

    private const string ThreadPath = "notifications/threads/";

    private readonly IGitHubClient _client;

    /// <summary>Creates the service over the one API client.</summary>
    public GitHubNotificationService(IGitHubClient client)
    {
        _client = client;
    }

    /// <inheritdoc />
    public async Task<PagedResult<NotificationSummary>> GetNotificationsAsync(NotificationQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);

        var pageSize = Math.Clamp(query.Request.PageSize, 1, MaxPageSize);
        var page = PageNumber(query.Request.Cursor);

        // REST pages by number, so the page number is the cursor this list carries. "all" is left out
        // for the unread filter rather than sent as false, which is the documented default.
        var parameters = new Dictionary<string, string?>
        {
            ["all"] = query.Filter == NotificationFilter.All ? "true" : null,
            ["per_page"] = NumberText.Format(pageSize),
            ["page"] = NumberText.Format(page),
        };

        var rows = await _client.GetAsync<List<NotificationPayload>>(ListPath, parameters, ct).ConfigureAwait(false);

        var items = new List<NotificationSummary>();

        foreach (var row in rows ?? new List<NotificationPayload>())
        {
            items.Add(ToSummary(row));
        }

        // A full page means another one may follow; a short page is the end. There is no total to ask for.
        var next = items.Count == pageSize ? NumberText.Format(page + 1) : null;

        return new PagedResult<NotificationSummary>(items, next, 0);
    }

    /// <inheritdoc />
    public async Task MarkReadAsync(string id, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);

        await _client
            .SendAsync<NotificationAck>(HttpMethod.Patch, ThreadPath + Uri.EscapeDataString(id), body: null, ct)
            .ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task MarkAllReadAsync(CancellationToken ct)
    {
        // "last_read_at" is deliberately not sent: with it, GitHub leaves anything updated after that
        // moment unread, which is the opposite of what the button says. Omitting it marks all as read.
        await _client
            .SendAsync<NotificationAck>(HttpMethod.Put, ListPath, new MarkAllReadBody(), ct)
            .ConfigureAwait(false);
    }

    private static int PageNumber(string? cursor)
    {
        if (string.IsNullOrEmpty(cursor))
        {
            return 1;
        }

        return int.TryParse(cursor, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var page) && page > 0
            ? page
            : 1;
    }

    private static NotificationSummary ToSummary(NotificationPayload row)
    {
        return new NotificationSummary(
            row.Id ?? string.Empty,
            row.Reason ?? string.Empty,
            row.Subject?.Title ?? string.Empty,
            row.Repository?.FullName ?? string.Empty,
            row.UpdatedAt,
            row.Unread,
            row.Subject?.Type ?? string.Empty,
            row.Subject?.Url);
    }

    /// <summary>One notification, as the list endpoint sends it.</summary>
    internal sealed class NotificationPayload
    {
        [JsonPropertyName("id")]
        public string? Id { get; set; }

        [JsonPropertyName("unread")]
        public bool Unread { get; set; }

        [JsonPropertyName("reason")]
        public string? Reason { get; set; }

        [JsonPropertyName("updated_at")]
        public DateTimeOffset UpdatedAt { get; set; }

        [JsonPropertyName("subject")]
        public NotificationSubjectPayload? Subject { get; set; }

        [JsonPropertyName("repository")]
        public NotificationRepositoryPayload? Repository { get; set; }
    }

    /// <summary>subject: what the notification is about, where it lives, and its type.</summary>
    internal sealed class NotificationSubjectPayload
    {
        [JsonPropertyName("title")]
        public string? Title { get; set; }

        [JsonPropertyName("url")]
        public string? Url { get; set; }

        [JsonPropertyName("type")]
        public string? Type { get; set; }
    }

    /// <summary>repository: the one field this screen needs, the owner and name together.</summary>
    internal sealed class NotificationRepositoryPayload
    {
        [JsonPropertyName("full_name")]
        public string? FullName { get; set; }
    }

    /// <summary>
    /// What a write answers with. 205 carries no body at all, and 202 carries a message object, so this
    /// shape accepts both without pretending either is a notification.
    /// </summary>
    internal sealed class NotificationAck
    {
        [JsonPropertyName("message")]
        public string? Message { get; set; }
    }

    /// <summary>The body of "mark all as read": read is true, and nothing else.</summary>
    internal sealed class MarkAllReadBody
    {
        [JsonPropertyName("read")]
        public bool Read => true;
    }
}
