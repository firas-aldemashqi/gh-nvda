using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using GhNvda.App.Controls;
using GhNvda.App.Shell;
using GhNvda.Contracts.Abstractions;
using GhNvda.Contracts.Localization;
using GhNvda.Contracts.Models;
using GhNvda.Contracts.Navigation;
using GhNvda.Services.Social;

namespace GhNvda.App.Screens.Social;

/// <summary>
/// One repository's relation to the signed-in account: star it or take the star back, choose why GitHub
/// sends its notifications, and follow or unfollow its owner when the owner is a user account.
///
/// What makes it safe for a reader who cannot see the screen:
///   a row's accessible name is the state GitHub holds, and its help text is the one action pressing it
///   performs, so tabbing announces the state and the action never has to be guessed;
///   a toggle's state changes only from what the service read back from GitHub, so a failed write leaves
///   the row announcing the old, true state and says in Arabic that it failed;
///   the star and follow buttons are plain buttons rather than toggle buttons, because a toggle button
///   flips its own announced state the moment it is pressed and would announce a change before GitHub
///   accepted it.
/// </summary>
public partial class RepositoryEngagementView : UserControl, IScreen, IFocusTarget
{
    private readonly ScreenContext _context;
    private readonly RepositoryParameter? _repository;

    private RepositoryEngagement? _engagement;
    private UserEngagement? _owner;
    private bool _busy;

    /// <summary>Creates the screen for one repository, or for no repository when the section is opened first.</summary>
    public RepositoryEngagementView(ScreenContext context, RepositoryParameter? repository)
    {
        _context = context;
        _repository = repository;

        InitializeComponent();

        HeadingText.Text = Ar.Social.Repository.Title;
        WatchHeading.Text = Ar.Social.Watch.Title;
        HintText.Text = Ar.Social.Repository.Hint;

        AutomationProperties.SetName(MetadataPane, Ar.Social.Repository.Metadata);
        AutomationProperties.SetName(StatusPane, Ar.A11y.Landmark.Status);
        AutomationProperties.SetName(WatchPanel, Ar.Social.Watch.Title);

        WatchAllActivity.Content = SocialText.WatchReasonName(WatchReason.AllActivity);
        WatchParticipating.Content = SocialText.WatchReasonName(WatchReason.Participating);
        WatchIgnore.Content = SocialText.WatchReasonName(WatchReason.Ignore);

        AutomationProperties.SetName(WatchAllActivity, SocialText.WatchReasonName(WatchReason.AllActivity));
        AutomationProperties.SetName(WatchParticipating, SocialText.WatchReasonName(WatchReason.Participating));
        AutomationProperties.SetName(WatchIgnore, SocialText.WatchReasonName(WatchReason.Ignore));

        StarButton.Click += (_, _) => _ = ToggleStarAsync();
        FollowButton.Click += (_, _) => _ = ToggleFollowAsync();
        WatchAllActivity.Click += (_, _) => _ = SetWatchAsync(WatchReason.AllActivity);
        WatchParticipating.Click += (_, _) => _ = SetWatchAsync(WatchReason.Participating);
        WatchIgnore.Click += (_, _) => _ = SetWatchAsync(WatchReason.Ignore);
    }

    /// <inheritdoc />
    public event EventHandler<AnnouncementRequest>? AnnouncementRequested;

    /// <inheritdoc />
    public string ScreenId => ScreenIds.RepositoryDetail;

    /// <inheritdoc />
    public string AccessibleName => Ar.Social.Repository.Title;

    /// <inheritdoc />
    public UIElement View => this;

    /// <inheritdoc />
    public IReadOnlyDictionary<KeyGesture, string> Shortcuts { get; } = new Dictionary<KeyGesture, string>
    {
        [new KeyGesture(Key.R, ModifierKeys.Control)] = Ar.Common.Refresh,
    };

    /// <inheritdoc />
    public Task LoadAsync(CancellationToken ct)
    {
        if (_repository is null)
        {
            ShowNoRepository();
            return Task.CompletedTask;
        }

        if (_context.IsDemoSession)
        {
            ShowDemoState();
            return Task.CompletedTask;
        }

        return ReloadAsync(ct);
    }

    /// <inheritdoc />
    public bool FocusElement(string elementId) => elementId switch
    {
        "star" => StarButton.IsVisible && StarButton.Focus(),
        "follow" => FollowButton.IsVisible && FollowButton.Focus(),
        "watch" => WatchPanel.IsVisible && WatchAllActivity.Focus(),
        "meta" => MetadataPane.Focus(),
        _ => false,
    };

    private async Task ReloadAsync(CancellationToken ct)
    {
        if (_repository is null || _busy)
        {
            return;
        }

        SetBusy(true);
        ShowStatus(Ar.Social.Repository.Loading);
        MetadataPane.SetReadableText(string.Empty);

        try
        {
            var engagement = await _context.Runner
                .RunAsync(
                    SocialOperations.Engagement,
                    token => _context.Social.GetRepositoryEngagementAsync(_repository.Owner, _repository.Name, token),
                    ct)
                .ConfigureAwait(true);

            if (engagement is null)
            {
                _engagement = null;
                _owner = null;
                Render();
                ShowStatus(Ar.Error.NotFound.Body);
                AnnouncementRequested?.Invoke(
                    this,
                    new AnnouncementRequest(Ar.Error.NotFound.Body, AnnouncementPriority.Assertive));
                return;
            }

            _engagement = engagement;
            _owner = engagement.CanFollow ? await ReadOwnerAsync(engagement, ct).ConfigureAwait(true) : null;

            Render();
            ShowStatus(Ar.Social.Repository.Loaded);
            AnnouncementRequested?.Invoke(
                this,
                new AnnouncementRequest(Ar.Social.Repository.Loaded, AnnouncementPriority.Polite));
        }
        catch (GitHubException failure)
        {
            ReportFailure(failure);
        }
        catch (OperationCanceledException)
        {
            ShowStatus(Ar.Device.Cancelled);
        }
        finally
        {
            SetBusy(false);
        }
    }

    /// <summary>
    /// The owner's follow relation. A user query that answers null is a state, not a failure: GitHub
    /// answers null for an organization, and the row is then not offered at all.
    /// </summary>
    private Task<UserEngagement?> ReadOwnerAsync(RepositoryEngagement engagement, CancellationToken ct) =>
        _context.Runner.RunAsync(
            SocialOperations.Engagement,
            token => _context.Social.GetUserEngagementAsync(engagement.OwnerLogin, token),
            ct);

    private async Task ToggleStarAsync()
    {
        if (_engagement is null || _busy || _repository is null)
        {
            return;
        }

        var target = !_engagement.Starred;
        var current = _engagement;

        SetBusy(true);

        try
        {
            var state = await _context.Runner
                .RunAsync(
                    SocialOperations.Star,
                    token => _context.Social.SetStarAsync(_repository.Owner, _repository.Name, target, current, token),
                    CancellationToken.None)
                .ConfigureAwait(true);

            _engagement = state;
            Render();
            Announce(SocialText.StarDone(state));
        }
        catch (GitHubException failure)
        {
            // Nothing is written into the state here: the row keeps announcing what GitHub held before
            // the attempt, which is the only state the app can still prove.
            Render();
            ReportFailure(failure);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async Task SetWatchAsync(WatchReason reason)
    {
        if (_engagement is null || _busy || _repository is null)
        {
            // A radio button that was clicked while nothing is loaded must not stay checked.
            Render();
            return;
        }

        if (_engagement.Watch == reason)
        {
            Render();
            return;
        }

        var current = _engagement;

        SetBusy(true);

        try
        {
            var state = await _context.Runner
                .RunAsync(
                    SocialOperations.Watch,
                    token => _context.Social.SetWatchAsync(_repository.Owner, _repository.Name, reason, current, token),
                    CancellationToken.None)
                .ConfigureAwait(true);

            _engagement = state;
            Render();
            Announce(SocialText.WatchDone(state));
        }
        catch (GitHubException failure)
        {
            Render();
            ReportFailure(failure);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async Task ToggleFollowAsync()
    {
        if (_engagement is null || _owner is null || _busy)
        {
            return;
        }

        var target = !_owner.Following;
        var current = _owner;
        var login = _owner.Login;

        SetBusy(true);

        try
        {
            var state = await _context.Runner
                .RunAsync(
                    SocialOperations.Follow,
                    token => _context.Social.SetFollowAsync(login, target, current, token),
                    CancellationToken.None)
                .ConfigureAwait(true);

            _owner = state;
            Render();
            Announce(SocialText.FollowDone(state));
        }
        catch (GitHubException failure)
        {
            Render();

            // A 403 here is usually the token not carrying the follow scope, and the generic permission
            // sentence would send the reader to look at the repository instead of at their sign-in.
            if (failure.Error.Kind == GitHubErrorKind.Permission)
            {
                ReportMessage(SocialText.FollowRefused(login), failure);
                return;
            }

            ReportFailure(failure);
        }
        finally
        {
            SetBusy(false);
        }
    }

    /// <summary>
    /// Draws every row from the state the service reported. It is the only place a row's announced state
    /// changes, so a failed toggle cannot leave a row claiming something GitHub did not confirm.
    /// </summary>
    private void Render()
    {
        var engagement = _engagement;

        if (engagement is null)
        {
            MetadataPane.SetReadableText(string.Empty);
            StarButton.Visibility = Visibility.Collapsed;
            FollowButton.Visibility = Visibility.Collapsed;
            WatchPanel.Visibility = Visibility.Collapsed;
            return;
        }

        HeadingText.Text = Bidi.Isolate(engagement.FullName);
        MetadataPane.SetReadableText(string.Join(Environment.NewLine, SocialText.MetadataLines(engagement, _owner)));

        StarButton.Content = SocialText.StarRow(engagement);
        AutomationProperties.SetName(StarButton, SocialText.StarRow(engagement));
        AutomationProperties.SetHelpText(StarButton, SocialText.StarAction(engagement));
        StarButton.Visibility = Visibility.Visible;

        var unavailable = SocialText.FollowUnavailable(engagement);

        if (unavailable.Length > 0 || _owner is null)
        {
            FollowButton.Visibility = Visibility.Collapsed;
        }
        else
        {
            FollowButton.Content = SocialText.FollowRow(_owner);
            AutomationProperties.SetName(FollowButton, SocialText.FollowRow(_owner));
            AutomationProperties.SetHelpText(FollowButton, SocialText.FollowAction(_owner));
            FollowButton.Visibility = Visibility.Visible;
        }

        WatchAllActivity.IsChecked = engagement.Watch == WatchReason.AllActivity;
        WatchParticipating.IsChecked = engagement.Watch == WatchReason.Participating;
        WatchIgnore.IsChecked = engagement.Watch == WatchReason.Ignore;
        WatchPanel.Visibility = Visibility.Visible;
    }

    /// <summary>
    /// Locks every control while a write is in flight, so a second press cannot start a second write on
    /// the same relation. The buttons keep their names, so a reader is never told a state that is not
    /// GitHub's.
    /// </summary>
    private void SetBusy(bool busy)
    {
        _busy = busy;

        var enabled = !busy && _engagement is not null;

        StarButton.IsEnabled = enabled;
        FollowButton.IsEnabled = enabled && _owner is not null;
        WatchAllActivity.IsEnabled = enabled;
        WatchParticipating.IsEnabled = enabled;
        WatchIgnore.IsEnabled = enabled;
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.R || (Keyboard.Modifiers & ModifierKeys.Control) != ModifierKeys.Control)
        {
            return;
        }

        e.Handled = true;

        if (_context.IsDemoSession)
        {
            ShowDemoState();
            return;
        }

        if (_repository is null)
        {
            ShowNoRepository();
            return;
        }

        _ = ReloadAsync(CancellationToken.None);
    }

    private void ShowNoRepository()
    {
        _engagement = null;
        _owner = null;
        Render();
        ShowStatus(Ar.Social.Repository.NoRepository);
        AnnouncementRequested?.Invoke(
            this,
            new AnnouncementRequest(Ar.Social.Repository.NoRepository, AnnouncementPriority.Polite));
    }

    /// <summary>
    /// The demo session has no GitHub account, so the screen says so in Arabic and offers no toggle.
    /// Nothing is requested, so nothing fails and no dialog lands on top of the shell.
    /// </summary>
    private void ShowDemoState()
    {
        _engagement = null;
        _owner = null;
        Render();
        ShowStatus(Ar.App.Demo.SignedOut);
        AnnouncementRequested?.Invoke(
            this,
            new AnnouncementRequest(Ar.App.Demo.SignedOut, AnnouncementPriority.Polite));
    }

    private void ReportFailure(GitHubException failure)
    {
        var message = ErrorText.Body(failure.Error);
        ReportMessage(message, failure);
    }

    private void ReportMessage(string message, GitHubException failure)
    {
        ShowStatus(message);
        AnnouncementRequested?.Invoke(this, new AnnouncementRequest(message, AnnouncementPriority.Assertive));
        ErrorDialog.Show(Window.GetWindow(this), failure.Error);
    }

    private void Announce(string text) =>
        AnnouncementRequested?.Invoke(this, new AnnouncementRequest(text, AnnouncementPriority.Polite));

    private void ShowStatus(string text) => StatusPane.SetReadableText(text);
}
