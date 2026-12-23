namespace GhNvda.App.Screens.Releases;

/// <summary>
/// What the release form is opened for. One screen carries both jobs because they are the same form over
/// the same five facts, and a second screen that repeats the fields would be a second place for them to
/// drift apart.
///
/// A create has no release id and no current values. An edit carries the id GitHub addresses the release
/// by and the values the release has now, so the form opens on what exists instead of on an empty box that
/// would silently clear a release's notes if it were saved untouched.
/// </summary>
public sealed record ReleaseComposeParameter(
    string Owner,
    string Name,
    long ReleaseId = 0,
    string? TagName = null,
    string? ReleaseName = null,
    string? Body = null,
    bool IsDraft = false,
    bool IsPrerelease = false)
{
    /// <summary>"owner/name", exactly as GitHub writes it.</summary>
    public string FullName => Owner + "/" + Name;

    /// <summary>True when this is an edit of a release that exists, and false when it is a new one.</summary>
    public bool IsEdit => ReleaseId > 0;

    /// <summary>The tag the form opens on: the release's own tag when editing, empty when creating.</summary>
    public string InitialTag => TagName ?? string.Empty;

    /// <summary>The name the form opens on, empty when the release has none.</summary>
    public string InitialName => ReleaseName ?? string.Empty;

    /// <summary>The notes the form opens on, empty when the release has none.</summary>
    public string InitialBody => Body ?? string.Empty;
}
