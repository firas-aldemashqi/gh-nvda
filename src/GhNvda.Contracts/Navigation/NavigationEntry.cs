namespace GhNvda.Contracts.Navigation;

/// <summary>
/// One place the app can be. The back and forward stacks hold these, so returning to a place also
/// returns focus to the element the user was on, by id and not by position.
///
/// The title is the Arabic text, already resolved from the catalog, not a key: the app is Arabic only,
/// and a screen needs a name to announce the moment it is created.
/// </summary>
public sealed record NavigationEntry(
    string ScreenId,
    ShellRegionId Region,
    string Title,
    object? Parameter = null,
    string? FocusElementId = null);
