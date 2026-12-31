using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using GhNvda.App.Accessibility;
using GhNvda.App.Composition;
using GhNvda.App.Controls;
using GhNvda.App.Screens;
using GhNvda.App.Screens.Actions;
using GhNvda.App.Screens.Assistant;
using GhNvda.App.Screens.Code;
using GhNvda.App.Screens.Discussions;
using GhNvda.App.Screens.Gists;
using GhNvda.App.Screens.Projects;
using GhNvda.App.Screens.PullRequests;
using GhNvda.App.Screens.Search;
using GhNvda.App.Screens.Security;
using GhNvda.App.Screens.Social;
using GhNvda.App.Screens.Wiki;
using GhNvda.Contracts.Abstractions;
using GhNvda.Contracts.Formatting;
using GhNvda.Contracts.Localization;
using GhNvda.Contracts.Logging;
using GhNvda.Contracts.Models;
using GhNvda.Contracts.Navigation;
using GhNvda.Services.Auth;
using GhNvda.Services.Navigation;
using GhNvda.Services.Assistant;
using GhNvda.Services.Sample;
using GhNvda.Services.Shell;
using GhNvda.Services.Search;
using GhNvda.Services.Notifications;
using GhNvda.Services.Updates;

namespace GhNvda.App.Shell;

/// <summary>
/// The shell: five regions, F6 between them, a sidebar of sections, and whatever screen the navigation
/// service reports. It hosts screens and forwards their announcements; it never talks to GitHub itself.
/// </summary>
public partial class ShellView : UserControl, ILayoutRegions
{
    private readonly AppServices _services;
    private readonly AccountInfo _account;
    private readonly Dictionary<ShellRegionId, Func<UIElement?>> _focusTargets = new();

    private ShellRegionId _currentRegion = ShellRegionId.Sidebar;
    private string? _lastAnnouncement;
    private bool _loaded;
    private bool _checkingUpdates;
    private IScreen? _listScreen;
    private IScreen? _detailScreen;
    private NavigationEntry? _listEntry;
    private IssueListParameter? _currentRepository;
    private IssueDetailParameter? _currentIssue;
    private string? _currentBranch;
    private SearchKind _searchKind = SearchKind.Repositories;
    private PullRequestDetailParameter? _currentPullRequest;
    private string? _requestedSection;
    private AssistantContext? _assistantContext;
    private string? _currentReleaseTag;

    /// <summary>Creates the shell for one signed-in account.</summary>
    public ShellView(AppServices services, AccountInfo account)
    {
        _services = services;
        _account = account;

        InitializeComponent();

        LocalizeChrome();
        BuildSidebar();
        BuildFocusTargets();

        _services.Navigation.CurrentChanged += OnNavigationChanged;

        LayoutRegions = new[]
        {
            new LayoutRegion("TopBarRegion", TopBarRegion),
            new LayoutRegion("SidebarRegion", SidebarRegion),
            new LayoutRegion("ListRegion", ListRegion),
            new LayoutRegion("DetailRegion", DetailRegion),
            new LayoutRegion("StatusBarRegion", StatusBarRegion),
        };

        // Screens ask the shell to navigate and tell it which row holds focus; the shell owns both.
        _services.ScreenContext.Navigate = NavigateFromScreenAsync;
        _services.ScreenContext.RecordFocus = RecordFocus;

        // A demo shell has no token, so the screens must not ask GitHub for anything: they say in Arabic
        // that there is no account. This is what keeps the demo path coherent instead of a failed request
        // with an error dialog over the shell.
        // The sample session is not the demo session: it has rows, so its screens load instead of saying
        // there is no account. Only the demo session, which has nothing to show, short-circuits them.
        _services.ScreenContext.IsDemoSession = IsDemoSession && !_services.ScreenContext.IsSampleSession;

        // The account panel reads the account the shell was opened for, so the panel never guesses.
        _services.ScreenContext.Account = _account;

        // The assistant's three ready actions work on what the user is looking at, so the shell keeps the
        // last text a content screen published. Opening the assistant does not clear it.
        _services.ScreenContext.CurrentAssistantContext = () => _assistantContext;

        // The sample session opens inside a repository, so the sections that need one show rows instead of
        // asking which repository to use. This runs before the first navigation, including the section a
        // screenshot run names.
        if (_services.ScreenContext.IsSampleSession && _currentRepository is null)
        {
            Remember(SampleData.RepositoryOwner, SampleData.RepositoryName, null);
        }
    }

    /// <summary>
    /// True when this shell was opened by the demo session rather than by a GitHub sign-in, which is
    /// the one case that shows the demo banner. The demo session is the only placeholder left, so this
    /// is what the old placeholder switch became.
    /// </summary>
    private bool IsDemoSession =>
        string.Equals(_account.Login, PlaceholderAuthService.DemoLogin, StringComparison.Ordinal);

    /// <summary>
    /// The sidebar, built from the one list in the services layer, so the sections the app shows and the
    /// sections the tests know about cannot drift apart.
    /// </summary>
    private static IReadOnlyList<SectionNode> Sections { get; } = ShellSections.All
        .Select(section => new SectionNode(Strings.Get(section.TitleKey), section.ScreenId))
        .ToList();

    /// <summary>
    /// Raised when the account is gone from this machine and the app has to show the sign-in screen
    /// again. The shell does not decide what happens next; the application does.
    /// </summary>
    public event EventHandler? SignedOut;

    /// <summary>The five regions, in reading order, as the layout report and the capture step read them.</summary>
    public IReadOnlyList<LayoutRegion> LayoutRegions { get; }

    /// <summary>
    /// The screen the list region is showing, by screen id. Null before the first navigation.
    /// </summary>
    public string? CurrentScreenId => _listEntry?.ScreenId;

    /// <summary>
    /// Opens one sidebar section by its screen id. The screenshot step uses it to photograph a section
    /// without a mouse; every other caller goes through the sidebar itself.
    ///
    /// The request is remembered as well as applied, because the shell's own load step runs after this and
    /// used to open the configured start section over it, which is how thirteen screenshots of thirteen
    /// sections all photographed the repository list. Returns false when the section cannot be opened, so a
    /// caller can say which one it was instead of photographing whatever was already on screen.
    /// </summary>
    public bool OpenSection(string screenId)
    {
        _requestedSection = screenId;

        if (!ShellSections.CanOpen(screenId, _currentRepository is not null))
        {
            return false;
        }

        if (_loaded)
        {
            return NavigateSection(screenId);
        }

        // Not loaded yet: OnLoaded opens it, through the same rule, once the sidebar exists.
        return true;
    }

    /// <summary>Puts focus in the sidebar, so the first thing the reader lands on is the app's navigation.</summary>
    public void FocusFirstRegion()
    {
        _currentRegion = ShellRegionId.Sidebar;
        FocusUtility.FocusFirst(SectionsList);
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (_loaded)
        {
            return;
        }

        _loaded = true;

        UpdateStatusBar();
        ShowDetailPlaceholder();

        if (IsDemoSession && !_services.ScreenContext.IsSampleSession)
        {
            Announce(Ar.App.Demo.Banner, assertive: false);
        }

        // A request wins over the configured start section: the screenshot step asks for one section and
        // the shell must open that one, not the one the user chose in settings.
        SelectSection(SectionForStart(ShellSections.Start(_requestedSection, _services.Settings.StartSection).ScreenId));

        // Check for a newer public release quietly once on startup for real sessions (never in demo/sample).
        if (!IsDemoSession && !_services.ScreenContext.IsSampleSession)
        {
            _ = CheckForUpdatesAsync(interactive: false);
        }
    }

    /// <summary>
    /// The section the app opens on: the one the user chose in the settings screen, or the repository
    /// list. An id this shell does not know, including the ones a later build adds, falls back to the
    /// repository list instead of opening nothing.
    /// </summary>
    private static SectionNode SectionForStart(string? startSection)
    {
        if (startSection is { Length: > 0 })
        {
            foreach (var section in Sections)
            {
                if (string.Equals(section.ScreenId, startSection, StringComparison.Ordinal))
                {
                    return section;
                }
            }
        }

        return Sections[0];
    }

    private void LocalizeChrome()
    {
        AutomationProperties.SetName(TopBarRegion, Ar.A11y.Landmark.TopBar);
        AutomationProperties.SetName(SidebarRegion, Ar.A11y.Landmark.Navigation);
        AutomationProperties.SetName(ListRegion, Ar.A11y.Landmark.Main);
        AutomationProperties.SetName(DetailRegion, Ar.A11y.Landmark.Details);
        AutomationProperties.SetName(StatusBarRegion, Ar.A11y.Landmark.Status);

        AutomationProperties.SetName(SearchBox, Ar.A11y.Field.Search);
        AutomationProperties.SetHelpText(SearchBox, Ar.Search.Field.Hint);
        AutomationProperties.SetAcceleratorKey(SearchBox, "Ctrl+F");

        AccountButton.Content = _account.DisplayLabel;
        AutomationProperties.SetName(AccountButton, Strings.Format(Ar.Auth.SignIn.SignedAs, _account.DisplayLabel));
        AutomationProperties.SetHelpText(AccountButton, Ar.Nav.Accounts);
        AccountButton.Click += (_, _) => NavigateSection(ScreenIds.Accounts);

        StatusHeading.Text = Ar.A11y.Landmark.Status;
        AutomationProperties.SetHeadingLevel(StatusHeading, AutomationHeadingLevel.Level2);

        NotificationsButton.Content = Ar.Nav.Notifications;
        AutomationProperties.SetName(NotificationsButton, Ar.Nav.Notifications);
        NotificationsButton.Click += (_, _) => NavigateSection(ScreenIds.NotificationsList);

        RepositorySwitcherButton.Content = Ar.Repo.List.Title;
        AutomationProperties.SetName(RepositorySwitcherButton, Ar.Repo.List.Title);
        RepositorySwitcherButton.Click += (_, _) => NavigateSection(ScreenIds.RepositoriesList);

        AutomationProperties.SetName(SectionsList, Ar.A11y.Landmark.Navigation);
        AutomationProperties.SetHelpText(SectionsList, Ar.Nav.Hint.Sidebar);
        AutomationProperties.SetName(ListHost, Ar.A11y.Landmark.Main);
        AutomationProperties.SetName(DetailHost, Ar.A11y.Landmark.Details);
        AutomationProperties.SetName(StatusText, Ar.A11y.Landmark.Status);
    }

    /// <summary>
    /// Builds the sidebar as one flat list. Arrow keys move focus across sections without firing
    /// network requests on every step; Enter, Space, or clicking opens the highlighted section.
    /// PositionInSet and SizeOfSet are exposed via UIA so NVDA announces the index once without duplicating it.
    /// </summary>
    private void BuildSidebar()
    {
        var count = Sections.Count;

        for (var index = 0; index < count; index++)
        {
            var section = Sections[index];

            var item = new ListBoxItem
            {
                Content = section.Title,
                Tag = section,
            };

            AutomationProperties.SetName(item, section.Title);
            AutomationProperties.SetPositionInSet(item, index + 1);
            AutomationProperties.SetSizeOfSet(item, count);
            SectionsList.Items.Add(item);
        }

        SectionsList.PreviewKeyDown += OnSectionsListKeyDown;
        SectionsList.PreviewMouseLeftButtonUp += OnSectionsListMouseUp;
    }

    private void BuildFocusTargets()
    {
        _focusTargets[ShellRegionId.TopBar] = () => SearchBox;
        _focusTargets[ShellRegionId.Sidebar] = () => SectionsList;
        _focusTargets[ShellRegionId.List] = () => ListHost;
        _focusTargets[ShellRegionId.Detail] = () => DetailHost;
        _focusTargets[ShellRegionId.StatusBar] = () => StatusText;
    }

    private void OnSectionsListKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key is not (Key.Enter or Key.Space))
        {
            return;
        }

        if (SectionsList.SelectedItem is ListBoxItem { Tag: SectionNode node })
        {
            e.Handled = true;
            Navigate(node);
        }
    }

    private void OnSectionsListMouseUp(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is DependencyObject source && FindAncestor<ListBoxItem>(source) is { Tag: SectionNode node })
        {
            Navigate(node);
        }
    }

    private static T? FindAncestor<T>(DependencyObject current)
        where T : DependencyObject
    {
        while (current is not null)
        {
            if (current is T match)
            {
                return match;
            }

            current = VisualTreeHelper.GetParent(current);
        }

        return null;
    }

    private void SelectSection(SectionNode node)
    {
        if (MarkSectionSelected(node))
        {
            Navigate(node);
        }
    }

    /// <summary>
    /// Opens one sidebar section by its screen id rather than by its position, so a section inserted
    /// before it, as the profile section was, cannot silently move a shortcut onto another screen. The
    /// title is used only when more than one section shares an id, which happens with the stand-ins.
    /// </summary>
    private bool NavigateSection(string screenId, string? title = null)
    {
        foreach (var section in Sections)
        {
            if (!string.Equals(section.ScreenId, screenId, StringComparison.Ordinal))
            {
                continue;
            }

            if (title is not null && !string.Equals(section.Title, title, StringComparison.Ordinal))
            {
                continue;
            }

            SelectSection(section);
            return true;
        }

        return false;
    }

    /// <summary>Selects one sidebar entry without navigating, so the list and the content cannot disagree.</summary>
    private bool MarkSectionSelected(SectionNode node)
    {
        for (var index = 0; index < SectionsList.Items.Count; index++)
        {
            if (SectionsList.Items[index] is ListBoxItem { Tag: SectionNode candidate } && ReferenceEquals(candidate, node))
            {
                SectionsList.SelectedIndex = index;
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Opens the app on one notification, which is what activating a Windows notification does: the
    /// sidebar moves to the notification section, and the entry carries the row id so focus lands on that
    /// notification instead of at the top of the list. The window itself is brought forward by the caller.
    /// </summary>
    public void ShowNotification(string notificationId)
    {
        foreach (var section in Sections)
        {
            if (!string.Equals(section.ScreenId, ScreenIds.NotificationsList, StringComparison.Ordinal))
            {
                continue;
            }

            MarkSectionSelected(section);

            var entry = new NavigationEntry(
                section.ScreenId,
                ShellRegionId.List,
                section.Title,
                Parameter: null,
                NotificationText.FocusId(notificationId));

            _ = NavigateAsync(entry);
            return;
        }
    }

    private void Navigate(SectionNode node)
    {
        // The issue, code and actions sections always belong to a repository: the one last opened, or
        // none at all, in which case the screen says so instead of showing an empty list.
        object? parameter = node.ScreenId switch
        {
            ScreenIds.IssuesList => _currentRepository,
            ScreenIds.CodeTree => _currentRepository is null
                ? null
                : CodePathParameter.Root(_currentRepository.Owner, _currentRepository.Name),
            ScreenIds.ActionRuns => _currentRepository is null
                ? null
                : new ActionRunListParameter(_currentRepository.Owner, _currentRepository.Name),
            ScreenIds.ReleasesList => _currentRepository is { } repository
                ? new ReleaseListParameter(repository.Owner, repository.Name)
                : null,
            ScreenIds.Profile => ProfileParameter.Viewer,
            ScreenIds.PullRequestsList => _currentRepository is null
                ? null
                : new PullRequestListParameter(_currentRepository.Owner, _currentRepository.Name),
            ScreenIds.RepositoryDetail => _currentRepository is null
                ? null
                : new RepositoryParameter(_currentRepository.Owner, _currentRepository.Name),
            ScreenIds.SecurityAlerts => _currentRepository is null
                ? null
                : new SecurityParameter(_currentRepository.Owner, _currentRepository.Name),
            ScreenIds.DiscussionsList => _currentRepository is null
                ? null
                : new DiscussionListParameter(_currentRepository.Owner, _currentRepository.Name),
            ScreenIds.ProjectsList => _currentRepository is null
                ? null
                : new ProjectListParameter(_currentRepository.Owner, _currentRepository.Name),
            ScreenIds.WikiPage => _currentRepository is null
                ? null
                : new WikiParameter(_currentRepository.Owner, _currentRepository.Name),
            _ => null,
        };
        var entry = new NavigationEntry(node.ScreenId, ShellRegionId.List, node.Title, parameter);
        _ = NavigateAsync(entry);
    }

    private Task NavigateFromScreenAsync(NavigationEntry entry) => NavigateAsync(entry);

    /// <summary>
    /// Runs what is in the one search field. Typing never reaches this: it runs on Enter, on the run
    /// button of the results screen, or when the same words are asked for again. The kind is the one
    /// last used, and the results screen is where it changes.
    /// </summary>
    private void StartSearch()
    {
        var text = SearchBox.Text.Trim();

        if (text.Length == 0)
        {
            Announce(Ar.Search.Status.EmptyQuery, assertive: false);
            SearchBox.Focus();
            return;
        }

        // The kind the reader can see on the results screen wins over the one last run, so the list in
        // front of them and the search the field starts never disagree.
        var kind = _listScreen is SearchResultsView open ? open.Kind : _searchKind;

        var entry = new NavigationEntry(
            ScreenIds.SearchResults,
            ShellRegionId.List,
            Ar.Search.Title,
            new SearchParameter(text, kind));

        _ = NavigateAsync(entry);
    }

    private void RecordFocus(string? elementId)
    {
        if (_services.Navigation is NavigationService navigation)
        {
            navigation.RecordFocus(elementId);
        }
    }

    private async Task NavigateAsync(NavigationEntry entry)
    {
        try
        {
            await _services.Navigation.NavigateAsync(entry, CancellationToken.None).ConfigureAwait(true);
        }
        catch (Exception exception)
        {
            _services.Logger.Error(LogOperations.Navigation, exception);
        }
    }

    private void OnNavigationChanged(object? sender, NavigationEntry? entry) => _ = ShowEntryAsync(entry);

    private async Task ShowEntryAsync(NavigationEntry? entry)
    {
        if (entry is null)
        {
            return;
        }

        ApplyParameter(entry);

        // Coming back to the list the user left: keep the live screen, its loaded pages and its
        // selection, and only put focus back where it was. Rebuilding it would drop the reader to the
        // top of a freshly loaded first page.
        if (entry.Region != ShellRegionId.Detail
            && _listScreen is not null
            && _listEntry is not null
            && string.Equals(_listEntry.ScreenId, entry.ScreenId, StringComparison.Ordinal)
            && Equals(_listEntry.Parameter, entry.Parameter))
        {
            // Enter on the same words in the search field is a new request, not a reused screen: the
            // reader asked for the search again, so it runs again over the rows that are already there.
            if (_listScreen is SearchResultsView search)
            {
                _ = search.RunAgainAsync();
                return;
            }

            RestoreFocus(entry, _listScreen);
            return;
        }

        IScreen screen;
        try
        {
            screen = _services.Screens.Create(entry);
        }
        catch (Exception exception)
        {
            _services.Logger.Error(LogOperations.Navigation, exception);
            return;
        }

        screen.AnnouncementRequested += OnScreenAnnouncement;

        if (screen is Screens.Accounts.AccountsView accounts)
        {
            accounts.SignedOut += (_, _) => SignedOut?.Invoke(this, EventArgs.Empty);
        }

        if (entry.Region == ShellRegionId.Detail)
        {
            Detach(_detailScreen);
            _detailScreen = screen;
            DetailHost.Content = screen.View;
        }
        else
        {
            Detach(_listScreen);
            _listScreen = screen;
            _listEntry = entry;
            ListHost.Content = screen.View;
            ShowDetailPlaceholder();
        }

        try
        {
            await screen.LoadAsync(CancellationToken.None).ConfigureAwait(true);
        }
        catch (Exception exception)
        {
            _services.Logger.Error(LogOperations.Navigation, exception);
        }

        // After the screen has loaded, so a file's text or a commit's diff is there to be published.
        RememberAssistantContext(screen);
        RestoreFocus(entry, screen);
    }

    private void ApplyParameter(NavigationEntry entry)
    {
        switch (entry.Parameter)
        {
            case IssueListParameter repository:
                _currentRepository = repository;
                _currentIssue = null;
                _currentPullRequest = null;
                UpdateStatusBar();
                break;

            case IssueDetailParameter issue:
                _currentIssue = issue;
                UpdateStatusBar();
                break;

            case CodePathParameter tree:
                Remember(tree.Owner, tree.Name, tree.Branch);
                break;

            case CodeFileParameter file:
                Remember(file.Owner, file.Name, file.Branch);
                break;

            case CommitParameter commit:
                Remember(commit.Owner, commit.Name, _currentBranch);
                break;

            case CodeEditParameter edit:
                Remember(edit.Owner, edit.Name, edit.Branch);
                break;

            case CommitListParameter commits:
                Remember(commits.Owner, commits.Name, commits.Branch);
                break;

            case BlameParameter blame:
                Remember(blame.Owner, blame.Name, blame.Branch);
                break;

            case ActionRunListParameter runs:
                Remember(runs.Owner, runs.Name, null);
                break;

            case ActionRunParameter run:
                Remember(run.Owner, run.Name, _currentBranch);
                break;

            case SearchParameter search:
                _searchKind = search.Kind;
                break;

            case PullRequestListParameter pullRequests:
                Remember(pullRequests.Owner, pullRequests.Name, null);
                break;

            case PullRequestDetailParameter pullRequest:
                Remember(pullRequest.Owner, pullRequest.Name, null);
                _currentPullRequest = pullRequest;
                break;

            case RepositoryParameter repository:
                Remember(repository.Owner, repository.Name, null);
                break;

            // One repository field serves every section: whichever screen last named a repository is the
            // repository the other sections open too, which is what a person switching sections expects.
            case ReleaseListParameter releases:
                _currentRepository = new IssueListParameter(releases.Owner, releases.Name);
                _currentIssue = null;
                _currentBranch = null;
                _currentReleaseTag = null;
                UpdateStatusBar();
                break;

            case ReleaseDetailParameter release:
                _currentRepository = new IssueListParameter(release.Owner, release.Name);
                _currentReleaseTag = release.TagName;
                UpdateStatusBar();
                break;

            // The community screens belong to the repository they name, so opening one also makes it the
            // repository the other repository sections open. The gist screens name no repository: a gist
            // belongs to the account, so they leave the current one alone.
            case DiscussionListParameter discussions:
                Remember(discussions.Owner, discussions.Name, null);
                break;

            case DiscussionDetailParameter discussion:
                Remember(discussion.Owner, discussion.Name, null);
                break;

            case DiscussionComposeParameter discussionCompose:
                Remember(discussionCompose.Owner, discussionCompose.Name, null);
                break;

            case ProjectListParameter projects:
                Remember(projects.Owner, projects.Name, null);
                break;

            case ProjectDetailParameter project:
                Remember(project.Owner, project.Name, null);
                break;

            case WikiParameter wiki:
                Remember(wiki.Owner, wiki.Name, null);
                break;
        }
    }

    /// <summary>
    /// Remembers which repository, and which branch of it, the screens after this one belong to, so the
    /// sidebar's code and actions sections open on the repository the user was last inside.
    /// </summary>
    private void Remember(string owner, string name, string? branch)
    {
        _currentRepository = new IssueListParameter(owner, name);
        _currentIssue = null;
        _currentPullRequest = null;
        _currentBranch = string.IsNullOrEmpty(branch) ? null : branch;
        UpdateStatusBar();
    }

    /// <summary>
    /// Keeps the last text a screen published for the assistant. A screen with nothing to give leaves
    /// the previous one in place, which is what makes "open a file, then the assistant" work.
    /// </summary>
    private void RememberAssistantContext(IScreen? screen)
    {
        if (screen is IAssistantContextSource source
            && source.CurrentContext is { } context
            && !string.IsNullOrWhiteSpace(context.Text))
        {
            _assistantContext = context;
        }
    }

    private void RestoreFocus(NavigationEntry entry, IScreen screen)
    {
        if (entry.FocusElementId is { Length: > 0 } elementId
            && screen is IFocusTarget target
            && target.FocusElement(elementId))
        {
            Announce(Ar.A11y.Announce.FocusRestored, assertive: false);
            return;
        }

        // Opening a detail screen is a deliberate step, so focus follows the user into it. A list screen
        // leaves focus in the sidebar, unless the entry named an element that has since gone: then the
        // reader is put at the top of the screen rather than left wondering where focus went.
        if (entry.Region == ShellRegionId.Detail || entry.FocusElementId is { Length: > 0 })
        {
            FocusUtility.FocusFirst(screen.View);
        }
    }

    private void Detach(IScreen? screen)
    {
        if (screen is not null)
        {
            screen.AnnouncementRequested -= OnScreenAnnouncement;
        }
    }

    private void ShowDetailPlaceholder()
    {
        var pane = new ReadOnlyTextPane();
        var text = Ar.A11y.Announce.NothingToShow;
        AutomationProperties.SetName(pane, Ar.A11y.Landmark.Details);
        pane.SetReadableText(text);
        DetailHost.Content = pane;
    }

    private void OnScreenAnnouncement(object? sender, AnnouncementRequest request) =>
        Announce(request.ArabicText, request.Priority == AnnouncementPriority.Assertive);

    private void Announce(string text, bool assertive)
    {
        _lastAnnouncement = text;

        if (assertive)
        {
            _services.Announcer.AnnounceError(text);
        }
        else
        {
            _services.Announcer.Announce(text);
        }

        UpdateStatusBar();
    }

    private void UpdateStatusBar()
    {
        var parts = new List<string>();

        if (IsDemoSession)
        {
            parts.Add(Ar.App.Demo.Banner);
        }

        if (_services.ScreenContext.IsSampleSession)
        {
            parts.Add(Ar.App.Sample.Banner);
        }

        parts.Add(Strings.Format(
            Ar.Status.Repository,
            _currentRepository is { } repository ? Bidi.Isolate(repository.FullName) : Ar.Status.NoRepository));

        if (_currentIssue is { } issue)
        {
            parts.Add(Strings.Format(Ar.Status.Issue, Bidi.Isolate(NumberText.Format(issue.Number))));
        }
        // What the last exchange actually did, not a constant: the field used to say "no connection" beside
        // a rate-limit figure that could only have come from a successful call.
        parts.Add(ConnectionText.Field(_services.Client.Connection.State, IsDemoSession));

        if (_currentPullRequest is { } pullRequest)
        {
            parts.Add(Strings.Format(Ar.Status.PullRequest, Bidi.Isolate(NumberText.Format(pullRequest.Number))));
        }

        if (_currentBranch is { Length: > 0 } branch)
        {
            parts.Add(Strings.Format(Ar.Status.Branch, Bidi.Isolate(branch)));
        }

        if (_currentReleaseTag is { Length: > 0 } release)
        {
            parts.Add(Strings.Format(Ar.Status.Release, Bidi.Isolate(release)));
        }

        var rate = _services.Client.RateLimit;
        parts.Add(Strings.Format(Ar.Status.RateLimit, NumberText.Format(rate.Remaining), NumberText.Format(rate.Limit)));

        parts.Add(Strings.Format(
            Ar.Status.LastAnnouncement,
            _lastAnnouncement ?? Ar.Status.NoAnnouncement));

        parts.Add(Ar.Nav.Hint.Regions);

        var updatedText = string.Join(Environment.NewLine, parts);
        if (StatusText.IsKeyboardFocusWithin)
        {
            var previousCaret = StatusText.CaretIndex;
            StatusText.Text = updatedText;
            StatusText.CaretIndex = Math.Min(previousCaret, updatedText.Length);
        }
        else
        {
            StatusText.SetReadableText(updatedText);
        }
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        var modifiers = Keyboard.Modifiers;

        if (key == Key.F1 && modifiers == ModifierKeys.None)
        {
            var active = FocusUtility.ContainsFocus(DetailRegion) && _detailScreen is not null
                ? _detailScreen
                : _listScreen;
            ShortcutsDialog.Show(Window.GetWindow(this), active?.AccessibleName, active?.Shortcuts);
            e.Handled = true;
            return;
        }

        if (key == Key.F6)
        {
            CycleRegion((modifiers & ModifierKeys.Shift) == ModifierKeys.Shift);
            e.Handled = true;
            return;
        }

        if (key == Key.F && (modifiers & ModifierKeys.Control) == ModifierKeys.Control)
        {
            SearchBox.Focus();
            SearchBox.SelectAll();
            e.Handled = true;
            return;
        }

        if (key == Key.Enter && SearchBox.IsKeyboardFocusWithin)
        {
            StartSearch();
            e.Handled = true;
            return;
        }

        if (key == Key.L && (modifiers & ModifierKeys.Control) == ModifierKeys.Control)
        {
            NavigateSection(ScreenIds.ErrorLog);
            e.Handled = true;
            return;
        }

        if (key == Key.U && (modifiers & ModifierKeys.Control) == ModifierKeys.Control)
        {
            _ = CheckForUpdatesAsync(interactive: true);
            e.Handled = true;
            return;
        }

        if ((modifiers & ModifierKeys.Alt) == ModifierKeys.Alt && key == Key.Left)
        {
            _ = StepAsync(backwards: true);
            e.Handled = true;
            return;
        }

        if ((modifiers & ModifierKeys.Alt) == ModifierKeys.Alt && key == Key.Right)
        {
            _ = StepAsync(backwards: false);
            e.Handled = true;
        }
    }

    private async Task CheckForUpdatesAsync(bool interactive)
    {
        if (_checkingUpdates)
        {
            return;
        }

        _checkingUpdates = true;

        try
        {
            if (interactive)
            {
                Announce(Ar.Update.Status.Checking, assertive: false);
            }

            var result = await _services.Updates
                .CheckForUpdateAsync(GitHubUpdateService.CurrentVersion, GitHubUpdateService.DetectEdition(), CancellationToken.None)
                .ConfigureAwait(true);

            var status = result.StatusArguments.Count == 0
                ? Strings.Get(result.StatusKey)
                : Strings.FormatKey(result.StatusKey, result.StatusArguments.ToArray());

            if (result.Succeeded && result.IsUpdateAvailable)
            {
                Announce(status, assertive: false);

                if (interactive)
                {
                    var launched = UpdateDialog.Show(Window.GetWindow(this), _services.Updates, result);
                    if (launched)
                    {
                        Application.Current?.Shutdown();
                    }
                }
            }
            else if (interactive)
            {
                Announce(status, assertive: !result.Succeeded);
            }
        }
        catch (Exception exception)
        {
            _services.Logger.Error(LogOperations.UpdateCheck, exception);
            if (interactive)
            {
                Announce(Ar.Update.Status.Failed, assertive: true);
            }
        }
        finally
        {
            _checkingUpdates = false;
        }
    }

    private async Task StepAsync(bool backwards)
    {
        try
        {
            if (backwards)
            {
                await _services.Navigation.GoBackAsync(CancellationToken.None).ConfigureAwait(true);
            }
            else
            {
                await _services.Navigation.GoForwardAsync(CancellationToken.None).ConfigureAwait(true);
            }
        }
        catch (Exception exception)
        {
            _services.Logger.Error(LogOperations.Navigation, exception);
        }
    }

    private ShellRegionId ResolveCurrentRegion()
    {
        if (FocusUtility.ContainsFocus(TopBarRegion))
        {
            return ShellRegionId.TopBar;
        }

        if (FocusUtility.ContainsFocus(SidebarRegion))
        {
            return ShellRegionId.Sidebar;
        }

        if (FocusUtility.ContainsFocus(ListRegion))
        {
            return ShellRegionId.List;
        }

        if (FocusUtility.ContainsFocus(DetailRegion))
        {
            return ShellRegionId.Detail;
        }

        if (FocusUtility.ContainsFocus(StatusBarRegion))
        {
            return ShellRegionId.StatusBar;
        }

        return _currentRegion;
    }

    private void CycleRegion(bool backwards)
    {
        _currentRegion = ShellRegions.Next(ResolveCurrentRegion(), backwards);

        if (!_focusTargets.TryGetValue(_currentRegion, out var target))
        {
            return;
        }

        if (!FocusUtility.FocusFirst(target()))
        {
            return;
        }

        var name = ShellRegions.NameKeyOf(_currentRegion);
        Announce(Strings.Format(Ar.A11y.Announce.Region, name), assertive: false);
    }

    private sealed record SectionNode(string Title, string ScreenId);
}
