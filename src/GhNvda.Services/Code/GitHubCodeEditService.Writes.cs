using System.Text.Json.Serialization;
using GhNvda.Contracts.Abstractions;

namespace GhNvda.Services.Code;

/// <summary>
/// Creating a branch, through the two git endpoints GitHub documents:
///   the source branch's commit:
///   https://docs.github.com/en/rest/git/refs#get-a-reference
///   the new reference:
///   https://docs.github.com/en/rest/git/refs#create-a-reference
///
/// A reference is created from a commit hash, so the source is read first and a source that cannot be
/// read is a failure rather than a branch built on a guess. GitHub rejects an empty repository here, and
/// its 409 and 422 come back as classified failures through the client.
/// </summary>
public sealed partial class GitHubCodeEditService
{
    /// <inheritdoc />
    public async Task<CreatedBranch?> CreateBranchAsync(string owner, string name, string branch, string source, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(owner);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(branch);
        ArgumentException.ThrowIfNullOrWhiteSpace(source);

        var repository = "repos/" + Uri.EscapeDataString(owner) + "/" + Uri.EscapeDataString(name);

        var reference = await _client
            .GetAsync<GitReference>(repository + "/git/ref/heads/" + EscapePath(CleanPath(source)), null, ct)
            .ConfigureAwait(false);

        if (reference?.Object?.Sha is not { Length: > 0 } sha)
        {
            return null;
        }

        var created = await _client
            .SendAsync<GitReference>(
                HttpMethod.Post,
                repository + "/git/refs",
                new CreateReferencePayload { Ref = "refs/heads/" + CleanPath(branch), Sha = sha },
                ct)
            .ConfigureAwait(false);

        return created?.Ref is { Length: > 0 } written
            ? new CreatedBranch(written["refs/heads/".Length..], created.Object?.Sha ?? sha)
            : null;
    }

    /// <summary>One reference as the git endpoints write it.</summary>
    internal sealed class GitReference
    {
        [JsonPropertyName("ref")]
        public string? Ref { get; set; }

        [JsonPropertyName("object")]
        public GitReferenceObject? Object { get; set; }
    }

    /// <summary>The commit a reference points at.</summary>
    internal sealed class GitReferenceObject
    {
        [JsonPropertyName("sha")]
        public string? Sha { get; set; }
    }

    /// <summary>The body the create-reference endpoint takes.</summary>
    internal sealed class CreateReferencePayload
    {
        [JsonPropertyName("ref")]
        public string Ref { get; set; } = string.Empty;

        [JsonPropertyName("sha")]
        public string Sha { get; set; } = string.Empty;
    }
}
