using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using GhNvda.App.Accessibility;
using GhNvda.App.Composition;
using GhNvda.App.Controls;
using GhNvda.App.Screens;
using GhNvda.Contracts.Abstractions;
using GhNvda.Contracts.Formatting;
using GhNvda.Contracts.Localization;
using GhNvda.Contracts.Logging;
using GhNvda.Contracts.Models;
using GhNvda.Contracts.Navigation;
using GhNvda.Services.Auth;
using GhNvda.Services.Navigation;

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
    private bool _suppressSectionChange;
    private bool _loaded;
    private IScreen? _listScreen;
    private IScreen? _detailScreen;
    private NavigationEntry? _listEntry;
    private IssueListParameter? _currentRepository;
    private IssueDetailParameter? _currentIssue;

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
        _services.ScreenContext.IsDemoSession = IsDemoSession;
    }

    /// <summary>
    /// True when this shell was opened by the demo session rather than by a GitHub sign-in, which is
    /// the one case that shows the demo banner. The demo session is the only placeholder left, so this
    /// is what the old placeholder switch became.
    /// </summary>
    private bool IsDemoSession =>
        string.Equals(_account.Login, PlaceholderAuthService.DemoLogin, StringComparison.Ordinal);

    private static IReadOnlyList<SectionNode> Sections { get; } = new[]
    {
        new SectionNode(Ar.Nav.Repositories, ScreenIds.RepositoriesList),
        new SectionNode(Ar.Nav.Issues, ScreenIds.IssuesList),
        new SectionNode(Ar.Nav.PullRequests, ScreenIds.NotBuilt),
        new SectionNode(Ar.Nav.Code, ScreenIds.NotBuilt),
        new SectionNode(Ar.Nav.Actions, ScreenIds.NotBuilt),
        new SectionNode(Ar.Nav.Releases, ScreenIds.NotBuilt),
        new SectionNode(Ar.Nav.Notifications, ScreenIds.NotBuilt),
        new SectionNode(Ar.Log.Title, ScreenIds.ErrorLog),
        new SectionNode(Ar.Nav.Settings, ScreenIds.NotBuilt),
    };

    /// <summary>The five regions, in reading order, as the layout report and the capture step read them.</summary>
    public IReadOnlyList<LayoutRegion> LayoutRegions { get; }

    /// <summary>Puts focus in the sidebar, so the first thing the reader lands on is the app's navigation.</summary>
    public void FocusFirstRegion()
    {
        _currentRegion = ShellRegionId.Sidebar;
        FocusUtility.FocusFirst(SectionsTree);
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

        if (IsDemoSession)
        {
            Announce(Ar.App.Demo.Banner, assertive: false);
        }

        SelectSection(Sections[0]);
    }

    private void LocalizeChrome()
    {
        AutomationProperties.SetName(TopBarRegion, Ar.A11y.Landmark.TopBar);
        AutomationProperties.SetName(SidebarRegion, Ar.A11y.Landmark.Navigation);
        AutomationProperties.SetName(ListRegion, Ar.A11y.Landmark.Main);
        AutomationProperties.SetName(DetailRegion, Ar.A11y.Landmark.Details);
        AutomationProperties.SetName(StatusBarRegion, Ar.A11y.Landmark.Status);

        AutomationProperties.SetName(SearchBox, Ar.A11y.Field.Search);

        NotificationsButton.Content = Ar.Nav.Notifications;
        AutomationProperties.SetName(NotificationsButton, Ar.Nav.Notifications);
        NotificationsButton.Click += (_, _) => Navigate(Sections[6]);

        RepositorySwitcherButton.Content = Ar.Repo.List.Title;
        AutomationProperties.SetName(RepositorySwitcherButton, Ar.Repo.List.Title);
        RepositorySwitcherButton.Click += (_, _) => Navigate(Sections[0]);

        AutomationProperties.SetName(SectionsTree, Ar.A11y.Landmark.Navigation);
        AutomationProperties.SetName(ListHost, Ar.A11y.Landmark.Main);
        AutomationProperties.SetName(DetailHost, Ar.A11y.Landmark.Details);
        AutomationProperties.SetName(StatusText, Ar.A11y.Landmark.Status);
    }

    private void BuildSidebar()
    {
        var root = new TreeViewItem
        {
            Header = Strings.Format(Ar.Auth.SignIn.SignedAs, _account.DisplayLabel),
            IsExpanded = true,
        };

        foreach (var section in Sections)
        {
            root.Items.Add(new TreeViewItem
            {
                Header = section.Title,
                Tag = section,
            });
        }

        SectionsTree.Items.Add(root);
        SectionsTree.SelectedItemChanged += OnSectionSelected;
    }

    private void BuildFocusTargets()
    {
        _focusTargets[ShellRegionId.TopBar] = () => SearchBox;
        _focusTargets[ShellRegionId.Sidebar] = () => SectionsTree;
        _focusTargets[ShellRegionId.List] = () => ListHost;
        _focusTargets[ShellRegionId.Detail] = () => DetailHost;
        _focusTargets[ShellRegionId.StatusBar] = () => StatusText;
    }

    private void OnSectionSelected(object sender, RoutedPropertyChangedEventArgs<object> e)
    {
        if (_suppressSectionChange)
        {
            return;
        }

        if (SectionsTree.SelectedItem is TreeViewItem { Tag: SectionNode node })
        {
            Navigate(node);
        }
    }

    private void SelectSection(SectionNode node)
    {
        if (SectionsTree.Items.Count == 0 || SectionsTree.Items[0] is not TreeViewItem root)
        {
            return;
        }

        foreach (var item in root.Items)
        {
            if (item is TreeViewItem treeItem && ReferenceEquals(treeItem.Tag, node))
            {
                _suppressSectionChange = true;
                treeItem.IsSelected = true;
                _suppressSectionChange = false;
                Navigate(node);
                return;
            }
        }
    }

    private void Navigate(SectionNode node)
    {
        // The issue section always belongs to a repository: the one last opened, or none at all, in
        // which case the issue screen says so instead of showing an empty list.
        object? parameter = node.ScreenId == ScreenIds.IssuesList ? _currentRepository : null;
        var entry = new NavigationEntry(node.ScreenId, ShellRegionId.List, node.Title, parameter);
        _ = NavigateAsync(entry);
    }

    private Task NavigateFromScreenAsync(NavigationEntry entry) => NavigateAsync(entry);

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

        RestoreFocus(entry, screen);
    }

    private void ApplyParameter(NavigationEntry entry)
    {
        switch (entry.Parameter)
        {
            case IssueListParameter repository:
                _currentRepository = repository;
                _currentIssue = null;
                UpdateStatusBar();
                break;

            case IssueDetailParameter issue:
                _currentIssue = issue;
                UpdateStatusBar();
                break;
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

        parts.Add(Strings.Format(
            Ar.Status.Repository,
            _currentRepository is { } repository ? Bidi.Isolate(repository.FullName) : Ar.Status.NoRepository));

        if (_currentIssue is { } issue)
        {
            parts.Add(Strings.Format(Ar.Status.Issue, Bidi.Isolate(NumberText.Format(issue.Number))));
        }
        parts.Add(Strings.Format(Ar.Status.Connection, Ar.App.Status.Offline));

        var rate = _services.Client.RateLimit;
        parts.Add(Strings.Format(Ar.Status.RateLimit, NumberText.Format(rate.Remaining), NumberText.Format(rate.Limit)));

        parts.Add(Strings.Format(
            Ar.Status.LastAnnouncement,
            _lastAnnouncement ?? Ar.Status.NoAnnouncement));

        parts.Add(Ar.Nav.Hint.Regions);

        StatusText.SetReadableText(string.Join(Environment.NewLine, parts));
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        var modifiers = Keyboard.Modifiers;

        if (key == Key.F6)
        {
            CycleRegion((modifiers & ModifierKeys.Shift) == ModifierKeys.Shift);
            e.Handled = true;
            return;
        }

        if (key == Key.L && (modifiers & ModifierKeys.Control) == ModifierKeys.Control)
        {
            Navigate(Sections[7]);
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

    private void CycleRegion(bool backwards)
    {
        _currentRegion = ShellRegions.Next(_currentRegion, backwards);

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
