using System.Text.Json.Serialization;
using GhNvda.Contracts.Abstractions;

namespace GhNvda.Services.PullRequests;

/// <summary>
/// Opening a pull request, through the endpoint GitHub documents at
/// https://docs.github.com/en/rest/pulls/pulls#create-a-pull-request: <c>POST /repos/{owner}/{repo}/pulls</c>
/// with <c>head</c>, <c>base</c>, <c>title</c>, <c>body</c> and <c>draft</c>. The draft flag is passed by
/// the caller, because a pull request that notifies a reviewer is a decision, not a default.
/// </summary>
public sealed partial class GitHubPullRequestService
{
    /// <inheritdoc />
    public async Task<CreatedPullRequest?> CreatePullRequestAsync(
        string owner,
        string name,
        string head,
        string baseBranch,
        string title,
        string body,
        bool draft,
        CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(owner);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(head);
        ArgumentException.ThrowIfNullOrWhiteSpace(baseBranch);
        ArgumentException.ThrowIfNullOrWhiteSpace(title);

        var payload = new CreatePullRequestPayload
        {
            Title = title,
            Head = head,
            Base = baseBranch,
            Body = body,
            Draft = draft,
        };

        var reply = await _client
            .SendAsync<CreatePullRequestResponse>(HttpMethod.Post, "repos/" + Uri.EscapeDataString(owner) + "/" + Uri.EscapeDataString(name) + "/pulls", payload, ct)
            .ConfigureAwait(false);

        return reply is null
            ? null
            : new CreatedPullRequest(reply.Number, reply.HtmlUrl ?? string.Empty, reply.Draft);
    }

    /// <summary>The body the create endpoint takes.</summary>
    internal sealed class CreatePullRequestPayload
    {
        [JsonPropertyName("title")]
        public string Title { get; set; } = string.Empty;

        [JsonPropertyName("head")]
        public string Head { get; set; } = string.Empty;

        [JsonPropertyName("base")]
        public string Base { get; set; } = string.Empty;

        [JsonPropertyName("body")]
        public string Body { get; set; } = string.Empty;

        [JsonPropertyName("draft")]
        public bool Draft { get; set; }
    }

    /// <summary>What the create endpoint answers: the pull request it opened.</summary>
    internal sealed class CreatePullRequestResponse
    {
        [JsonPropertyName("number")]
        public int Number { get; set; }

        [JsonPropertyName("html_url")]
        public string? HtmlUrl { get; set; }

        [JsonPropertyName("draft")]
        public bool Draft { get; set; }
    }
}
