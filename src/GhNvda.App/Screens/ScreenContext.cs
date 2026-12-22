using System.Windows;
using GhNvda.Contracts.Abstractions;
using GhNvda.Contracts.Logging;
using GhNvda.Contracts.Navigation;
using GhNvda.Services.Issues;

namespace GhNvda.App.Screens;

/// <summary>
/// What every screen is handed instead of the whole composition root: the services it may read, the
/// way to ask the shell to navigate, and the way to tell the shell which element holds focus so coming
/// back lands on the same row. The shell fills in the last two the moment it exists.
/// </summary>
public sealed class ScreenContext
{
    /// <summary>Creates the context over the services the screens read.</summary>
    public ScreenContext(
        IOperationRunner runner,
        IAppLogger logger,
        IErrorLogReader logReader,
        IRepositoryService repositories,
        IIssueService issues)
    {
        Runner = runner;
        Logger = logger;
        LogReader = logReader;
        Repositories = repositories;
        Issues = issues;
    }

    /// <summary>Runs an operation between two log entries and records its failure.</summary>
    public IOperationRunner Runner { get; }

    /// <summary>The log a screen writes to when it catches something itself.</summary>
    public IAppLogger Logger { get; }

    /// <summary>The log the log screen reads.</summary>
    public IErrorLogReader LogReader { get; }

    /// <summary>The repository list and one repository.</summary>
    public IRepositoryService Repositories { get; }

    /// <summary>The issues of one repository and one issue.</summary>
    public IIssueService Issues { get; }

    /// <summary>Asks the shell to go somewhere. The shell owns the navigation service.</summary>
    public Func<NavigationEntry, Task> Navigate { get; set; } = _ => Task.CompletedTask;

    /// <summary>Tells the shell which element the user is on, so back and forward can restore it.</summary>
    public Action<string?> RecordFocus { get; set; } = _ => { };

    /// <summary>
    /// True when the shell was opened by the demo session, which is not a GitHub sign-in. The screens
    /// then say in Arabic that there is no account, instead of asking GitHub for data that cannot come:
    /// a demo shell has no token, so every request would fail with a dialog over the shell.
    /// </summary>
    public bool IsDemoSession { get; set; }
}

/// <summary>
/// A screen that can put focus back on a named element. The shell asks for this after a back or a
/// forward step, with the id the entry was carrying, so the reader lands where they left rather than
/// at the top of the list.
/// </summary>
public interface IFocusTarget
{
    /// <summary>Focuses the element with this id. Returns false when the screen no longer has it.</summary>
    bool FocusElement(string elementId);
}

/// <summary>The parameter of an issue list entry: which repository the list belongs to.</summary>
public sealed record IssueListParameter(string Owner, string Name)
{
    /// <summary>"owner/name", exactly as GitHub writes it.</summary>
    public string FullName => Owner + "/" + Name;
}

/// <summary>The parameter of an issue detail entry: which issue, in which repository.</summary>
public sealed record IssueDetailParameter(string Owner, string Name, int Number)
{
    /// <summary>"owner/name", exactly as GitHub writes it.</summary>
    public string FullName => Owner + "/" + Name;
}
