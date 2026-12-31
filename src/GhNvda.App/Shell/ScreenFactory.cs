using GhNvda.App.Screens;
using GhNvda.App.Screens.Accounts;
using GhNvda.App.Screens.Actions;
using GhNvda.App.Screens.Assistant;
using GhNvda.App.Screens.Code;
using GhNvda.App.Screens.Discussions;
using GhNvda.App.Screens.Gists;
using GhNvda.App.Screens.Issues;
using GhNvda.App.Screens.Log;
using GhNvda.App.Screens.Notifications;
using GhNvda.App.Screens.Organizations;
using GhNvda.App.Screens.Security;
using GhNvda.App.Screens.Placeholder;
using GhNvda.App.Screens.Projects;
using GhNvda.App.Screens.PullRequests;
using GhNvda.App.Screens.Profiles;
using GhNvda.App.Screens.Releases;
using GhNvda.App.Screens.Repositories;
using GhNvda.App.Screens.Search;
using GhNvda.App.Screens.Social;
using GhNvda.App.Screens.Settings;
using GhNvda.App.Screens.Wiki;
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

            case ScreenIds.Accounts:
                return new AccountsView(_context);
            case ScreenIds.DiscussionsList:
                return new DiscussionListView(_context, entry.Parameter as DiscussionListParameter);

            case ScreenIds.DiscussionDetail:
                if (entry.Parameter is DiscussionDetailParameter discussion)
                {
                    return new DiscussionDetailView(_context, discussion);
                }

                return new NotBuiltView(entry.Title);

            case ScreenIds.DiscussionCompose:
                if (entry.Parameter is DiscussionComposeParameter newDiscussion)
                {
                    return new DiscussionComposeView(_context, newDiscussion);
                }

                return new NotBuiltView(entry.Title);

            case ScreenIds.ProjectsList:
                return new ProjectListView(_context, entry.Parameter as ProjectListParameter);

            case ScreenIds.ProjectDetail:
                if (entry.Parameter is ProjectDetailParameter project)
                {
                    return new ProjectDetailView(_context, project);
                }

                return new NotBuiltView(entry.Title);

            case ScreenIds.WikiPage:
                return new WikiPageView(_context, entry.Parameter as WikiParameter);

            case ScreenIds.GistsList:
                return new GistListView(_context);

            case ScreenIds.GistDetail:
                if (entry.Parameter is GistDetailParameter gist)
                {
                    return new GistDetailView(_context, gist);
                }

                return new NotBuiltView(entry.Title);

            case ScreenIds.GistCompose:
                return new GistComposeView(_context);


            case ScreenIds.CodeTree:
                return new CodeTreeView(_context, entry.Parameter as CodePathParameter);

            case ScreenIds.CodeFile:
                if (entry.Parameter is CodeFileParameter file)
                {
                    return new CodeFileView(_context, file);
                }

                return new NotBuiltView(entry.Title);

            case ScreenIds.Commit:
                if (entry.Parameter is CommitParameter commit)
                {
                    return new CommitView(_context, commit);
                }

                return new NotBuiltView(entry.Title);

            case ScreenIds.IssueCompose:
                if (entry.Parameter is IssueComposeParameter compose)
                {
                    return new IssueComposeView(_context, compose);
                }

                return new NotBuiltView(entry.Title);

            case ScreenIds.CodeCommits:
                if (entry.Parameter is CommitListParameter commits)
                {
                    return new CommitListView(_context, commits);
                }

                return new NotBuiltView(entry.Title);

            case ScreenIds.IssueEdit:
                if (entry.Parameter is IssueEditParameter issueEdit)
                {
                    return new IssueEditView(_context, issueEdit);
                }

                return new NotBuiltView(entry.Title);

            case ScreenIds.CodeBlame:
                if (entry.Parameter is BlameParameter blame)
                {
                    return new BlameView(_context, blame);
                }

                return new NotBuiltView(entry.Title);

            case ScreenIds.OrganizationsList:
                return new OrganizationListView(_context);

            case ScreenIds.OrganizationDetail:
                if (entry.Parameter is OrganizationParameter organization)
                {
                    return new OrganizationView(_context, organization);
                }

                return new NotBuiltView(entry.Title);

            case ScreenIds.SecurityAlerts:
                return new SecurityAlertsView(_context, entry.Parameter as SecurityParameter);

            case ScreenIds.CodeEdit:
                if (entry.Parameter is CodeEditParameter edit)
                {
                    return new CodeEditView(_context, edit);
                }

                return new NotBuiltView(entry.Title);

            case ScreenIds.ActionRuns:
                return new ActionRunsView(_context, entry.Parameter as ActionRunListParameter);

            case ScreenIds.ActionRun:
                if (entry.Parameter is ActionRunParameter run)
                {
                    return new ActionRunView(_context, run);
                }

                return new NotBuiltView(entry.Title);

            case ScreenIds.ReleasesList:
                return new ReleaseListView(_context, entry.Parameter as ReleaseListParameter);

            case ScreenIds.ReleaseDetail:
                if (entry.Parameter is ReleaseDetailParameter release)
                {
                    return new ReleaseDetailView(_context, release);
                }

                return new NotBuiltView(entry.Title);

            case ScreenIds.ReleaseCompose:
                if (entry.Parameter is ReleaseComposeParameter releaseCompose)
                {
                    return new ReleaseComposeView(_context, releaseCompose);
                }

                return new NotBuiltView(entry.Title);

            case ScreenIds.RepositoryCompose:
                return new RepositoryComposeView(_context);

            case ScreenIds.RepositorySettings:
                if (entry.Parameter is RepositorySettingsParameter settings)
                {
                    return new RepositorySettingsView(_context, settings);
                }

                return new NotBuiltView(entry.Title);

            case ScreenIds.RepositoryCollaborators:
                if (entry.Parameter is RepositorySettingsParameter collaborators)
                {
                    return new CollaboratorsView(_context, collaborators);
                }

                return new NotBuiltView(entry.Title);

            case ScreenIds.NotificationsList:
                return new NotificationsView(_context);

            case ScreenIds.Profile:
                return new ProfileView(_context, entry.Parameter as ProfileParameter);

            case ScreenIds.Assistant:
                return new AssistantView(_context);

            case ScreenIds.PullRequestsList:
                return new PullRequestListView(_context, entry.Parameter as PullRequestListParameter);

            case ScreenIds.PullRequestDetail:
                if (entry.Parameter is PullRequestDetailParameter pullRequest)
                {
                    return new PullRequestDetailView(_context, pullRequest);
                }

                return new NotBuiltView(entry.Title);

            case ScreenIds.PullRequestCompose:
                if (entry.Parameter is PullRequestComposeParameter pullRequestCompose)
                {
                    return new PullRequestComposeView(_context, pullRequestCompose);
                }

                return new NotBuiltView(entry.Title);

            case ScreenIds.RepositoryDetail:
                return new RepositoryEngagementView(_context, entry.Parameter as RepositoryParameter);

            case ScreenIds.StarredList:
                return new StarredRepositoriesView(_context);

            case ScreenIds.SearchResults:
                return new SearchResultsView(_context, entry.Parameter as SearchParameter);

            case ScreenIds.ErrorLog:
                return new ErrorLogView(_context.Runner, _context.LogReader, _context.Logger);

            case ScreenIds.Settings:
                return new SettingsView(_context.Settings, _context.Logger, _context.Updates);

            default:
                return new NotBuiltView(entry.Title);
        }
    }
}
