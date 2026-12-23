namespace GhNvda.Services.Wiki;

/// <summary>
/// One wiki page of one repository, as the screen shows it: the page's own name, its Markdown, the address
/// it lives at on GitHub, and whether it is too large to show whole.
///
/// <see cref="TooLarge"/> exists for the same reason the code screen refuses a file it cannot show in full:
/// a page that stops early and says nothing is the worst outcome for a reader who cannot see that it stops.
/// </summary>
public sealed record WikiPage(
    string RepositoryFullName,
    string PageName,
    string Markdown,
    string WebUrl,
    int CharacterCount,
    bool TooLarge);
