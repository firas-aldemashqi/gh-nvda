using GhNvda.App.Screens;
using GhNvda.App.Screens.Issues;
using GhNvda.App.Screens.Log;
using GhNvda.App.Screens.Placeholder;
using GhNvda.App.Screens.Repositories;
using GhNvda.Contracts.Navigation;

namespace GhNvda.App.Shell;

/// <summary>
/// Builds a screen for a navigation entry. One case per screen id; a work package that adds a screen
/// adds its id to ScreenIds, one case here, and nothing else in the shell changes.
/// A section this wave does not build gets the honest stand-in instead of an empty screen.
/// </summary>
public sealed class ScreenFactory : IScreenFactory
{
    private readonly ScreenContext _context;

    /// <summary>Creates the factory over the services the screens read.</summary>
    public ScreenFactory(ScreenContext context) => _context = context;

    /// <inheritdoc />
    public IScreen Create(NavigationEntry entry)
    {
        switch (entry.ScreenId)
        {
            case ScreenIds.RepositoriesList:
                return new RepositoriesView(_context);

            case ScreenIds.IssuesList:
                return new IssueListView(_context, entry.Parameter as IssueListParameter);

            case ScreenIds.IssueDetail:
                if (entry.Parameter is IssueDetailParameter detail)
                {
                    return new IssueDetailView(_context, detail);
                }

                return new NotBuiltView(entry.Title);

            case ScreenIds.ErrorLog:
                return new ErrorLogView(_context.Runner, _context.LogReader, _context.Logger);

            default:
                return new NotBuiltView(entry.Title);
        }
    }
}
