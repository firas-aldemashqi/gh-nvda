namespace GhNvda.Services.Shell;

/// <summary>
/// One entry of the sidebar: the screen it opens, the catalog key of its title, and whether it can only be
/// opened inside a repository.
///
/// It lives here, in a project with no WPF, because the two rules that decide what the shell shows are the
/// two things worth testing on a machine without a desktop: which section a request opens, and whether a
/// section has what it needs to open at all. The shell builds its sidebar from this list and asks it both
/// questions, so the list the tests see is the list the app shows.
/// </summary>
public sealed record ShellSection(string ScreenId, string TitleKey, bool NeedsRepository);

/// <summary>
/// The sidebar's sections, in reading order, and the rule that decides which one opens.
///
/// The rule exists because of a real defect: a request to open one section was applied and then silently
/// replaced by the configured start section, so thirteen screenshots of thirteen different sections all
/// photographed the same window. A request now wins over the configured start section, and a section that
/// needs a repository but has none is reported as unopenable instead of opening something else.
/// </summary>
public static class ShellSections
{
    /// <summary>The twenty sections, in the order the sidebar lists them.</summary>
    public static IReadOnlyList<ShellSection> All { get; } = new[]
    {
        new ShellSection("repositories.list", "Nav.Repositories", false),
        new ShellSection("starred.list", "Nav.Starred", false),
        new ShellSection("gists.list", "Nav.Gists", false),
        new ShellSection("repository.detail", "Nav.Repository", true),
        new ShellSection("issues.list", "Nav.Issues", true),
        new ShellSection("pr.list", "Nav.PullRequests", true),
        new ShellSection("discussions.list", "Nav.Discussions", true),
        new ShellSection("code.tree", "Nav.Code", true),
        new ShellSection("actions.runs", "Nav.Actions", true),
        new ShellSection("releases.list", "Nav.Releases", true),
        new ShellSection("security.list", "Nav.Security", true),
        new ShellSection("projects.list", "Nav.Projects", true),
        new ShellSection("wiki.page", "Nav.Wiki", true),
        new ShellSection("assistant.chat", "Nav.Assistant", false),
        new ShellSection("notifications.list", "Nav.Notifications", false),
        new ShellSection("organizations.list", "Nav.Organizations", false),
        new ShellSection("profile.view", "Nav.Profile", false),
        new ShellSection("log.list", "Log.Title", false),
        new ShellSection("accounts.panel", "Nav.Accounts", false),
        new ShellSection("settings.app", "Nav.Settings", false),
    };

    /// <summary>True when the id names a section this shell has.</summary>
    public static bool Knows(string? screenId) => Find(screenId) is not null;

    /// <summary>The section with this id, or null when there is none.</summary>
    public static ShellSection? Find(string? screenId) =>
        string.IsNullOrWhiteSpace(screenId)
            ? null
            : All.FirstOrDefault(section => string.Equals(section.ScreenId, screenId, StringComparison.Ordinal));

    /// <summary>
    /// The section to open when the shell starts: the one that was asked for, then the one the user chose
    /// in settings, then the first section. A request wins over the setting, because a request is a
    /// deliberate act in the moment and the setting is a preference from an earlier one.
    /// </summary>
    public static ShellSection Start(string? requested, string? configured) =>
        Find(requested) ?? Find(configured) ?? All[0];

    /// <summary>
    /// Whether this section can be opened at all right now: the ones that belong to a repository cannot
    /// open without one, and opening a different section instead is how a screenshot ends up photographing
    /// the wrong window.
    /// </summary>
    public static bool CanOpen(string? screenId, bool hasRepository)
    {
        var section = Find(screenId);
        return section is not null && (!section.NeedsRepository || hasRepository);
    }
}
