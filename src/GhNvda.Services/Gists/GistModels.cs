using GhNvda.Contracts.Models;

namespace GhNvda.Services.Gists;

/// <summary>
/// One file of a gist. <see cref="Truncated"/> is GitHub's own answer that the API returned only a part of
/// the file (its ceiling is one megabyte per file); a truncated file is never shown as if it were whole.
/// </summary>
public sealed record GistFile(
    string Name,
    string Content,
    bool Truncated,
    int Size,
    string? Language,
    string? RawUrl);

/// <summary>
/// One gist as the list shows it: its id (which every other call is addressed by), its description, whether
/// it is public or secret, how many files it holds, who owns it, when it changed, and its address.
/// https://docs.github.com/en/rest/gists/gists
/// </summary>
public sealed record GistSummary(
    string Id,
    string Description,
    bool Public,
    int FileCount,
    string OwnerLogin,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    string HtmlUrl);

/// <summary>One gist with its files and their text.</summary>
public sealed record GistDetail(
    string Id,
    string Description,
    bool Public,
    string OwnerLogin,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    int CommentCount,
    string HtmlUrl,
    IReadOnlyList<GistFile> Files);

/// <summary>
/// A gist about to be created: its description (which may be empty), whether it is public, and the one file
/// it starts with. GitHub requires at least one file, and a file with no name or no content is refused here
/// before any request leaves the app.
/// </summary>
public sealed record GistDraft(string Description, bool Public, string FileName, string Content)
{
    /// <summary>True when no file name was given, which GitHub rejects.</summary>
    public bool IsMissingFileName => string.IsNullOrWhiteSpace(FileName);

    /// <summary>True when the file has no content, which the app refuses to send.</summary>
    public bool IsMissingContent => string.IsNullOrWhiteSpace(Content);
}

/// <summary>
/// What one edit changes. A null member is left out of the request, so an edit that touches only the
/// description cannot rewrite a file by accident, and an edit that touches one file leaves the description
/// alone. Both null is refused before any request.
/// </summary>
public sealed record GistEdit(string GistId, string? Description, string? FileName, string? Content)
{
    /// <summary>True when the edit asks for nothing at all.</summary>
    public bool IsEmpty => Description is null && FileName is null && Content is null;

    /// <summary>True when a file was named but its content is blank, which the app refuses to send.</summary>
    public bool IsMissingContent => FileName is not null && string.IsNullOrWhiteSpace(Content);
}
