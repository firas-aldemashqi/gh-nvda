namespace GhNvda.App.Shell;

/// <summary>
/// The screen ids the shell knows how to build. Later work packages add their ids here and one case in
/// <see cref="ScreenFactory"/>; nothing else in the shell changes when a screen is added.
/// </summary>
public static class ScreenIds
{
    /// <summary>The repository list. Built in this wave.</summary>
    public const string RepositoriesList = "repositories.list";

    /// <summary>The issues of one repository. Built by WP3.</summary>
    public const string IssuesList = "issues.list";

    /// <summary>One issue, hosted in the detail region. Built by WP3.</summary>
    public const string IssueDetail = "issues.detail";

    /// <summary>The in-app log reader. Built in this wave.</summary>
    public const string ErrorLog = "log.list";

    /// <summary>A section this wave does not build yet.</summary>
    public const string NotBuilt = "notBuilt";
}
