using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using GhNvda.App.Controls;
using GhNvda.App.Shell;
using GhNvda.Contracts.Abstractions;
using GhNvda.Contracts.Localization;
using GhNvda.Contracts.Logging;
using GhNvda.Services.Settings;
using GhNvda.Services.Updates;

namespace GhNvda.App.Screens.Settings;

/// <summary>
/// The settings screen: one row per setting the app actually reads, each with a control that works from
/// the keyboard and a name that carries the setting and its current value.
///
/// There is no save button on purpose. A switch or a choice is written the moment it changes, and the
/// screen says so in one Arabic sentence; a screen reader user cannot see a dirty-state marker, so a
/// deferred save would be a change he has no way to confirm. When the write fails the value goes back to
/// what it was and the failure is announced assertively and logged, because a setting that silently did
/// not stick is the one defect this screen must never have.
///
/// The account and its token are not here: they belong to the accounts section, and a second switch that
/// signs out or drops a token would be a second way to do one thing.
/// </summary>
public partial class SettingsView : UserControl, IScreen
{
    private readonly IAppSettings _settings;
    private readonly IAppLogger _logger;
    private readonly GitHubUpdateService? _updates;
    private readonly IReadOnlyList<StartSectionChoice> _startSections;
    private readonly List<int> _retentionItems = new();

    /// <summary>True while the controls are being filled from the settings, so a fill never saves.</summary>
    private bool _updating;
    private bool _checkingUpdates;

    /// <summary>Creates the screen over the settings store, the log, and the optional auto-updater.</summary>
    public SettingsView(IAppSettings settings, IAppLogger logger, GitHubUpdateService? updates = null)
    {
        _settings = settings;
        _logger = logger;
        _updates = updates;

        // The sections a user can open on. Only the two that stand on their own are offered: the issue,
        // code and actions sections belong to a repository, and the app has none before the first list
        // loads, so choosing one of them would open a screen that can only say it has nothing to show.
        _startSections = new[]
        {
            new StartSectionChoice(ScreenIds.RepositoriesList, Ar.Nav.Repositories),
            new StartSectionChoice(ScreenIds.ErrorLog, Ar.Log.Title),
        };

        InitializeComponent();

        Localize();
        Wire();
    }

    /// <inheritdoc />
    public event EventHandler<AnnouncementRequest>? AnnouncementRequested;

    /// <inheritdoc />
    public string ScreenId => ScreenIds.Settings;

    /// <inheritdoc />
    public string AccessibleName => Ar.Settings.Title;

    /// <inheritdoc />
    public UIElement View => this;

    /// <inheritdoc />
    public IReadOnlyDictionary<KeyGesture, string> Shortcuts { get; } = new Dictionary<KeyGesture, string>();

    /// <inheritdoc />
    public Task LoadAsync(CancellationToken ct)
    {
        Refresh();
        return Task.CompletedTask;
    }

    private void Localize()
    {
        TitleText.Text = Ar.Settings.Title;
        HintText.Text = Ar.Settings.Hint.Saved;

        GeneralHeading.Text = Ar.Settings.Section.General;
        AccessibilityHeading.Text = Ar.Settings.Section.Accessibility;

        StartSectionLabel.Text = SettingsText.Name(SettingsOption.StartSection);
        StartSectionHelp.Text = SettingsText.Help(SettingsOption.StartSection);
        AutomationProperties.SetHelpText(StartSectionBox, SettingsText.Help(SettingsOption.StartSection));

        RetentionLabel.Text = SettingsText.Name(SettingsOption.LogRetentionDays);
        RetentionHelp.Text = SettingsText.Help(SettingsOption.LogRetentionDays);
        AutomationProperties.SetHelpText(RetentionBox, SettingsText.Help(SettingsOption.LogRetentionDays));

        NotificationsBox.Content = SettingsText.Name(SettingsOption.WindowsNotifications);
        NotificationsHelp.Text = SettingsText.Help(SettingsOption.WindowsNotifications);
        AutomationProperties.SetHelpText(NotificationsBox, SettingsText.Help(SettingsOption.WindowsNotifications));

        AnnounceProgressBox.Content = SettingsText.Name(SettingsOption.AnnounceProgress);
        AnnounceProgressHelp.Text = SettingsText.Help(SettingsOption.AnnounceProgress);
        AutomationProperties.SetHelpText(AnnounceProgressBox, SettingsText.Help(SettingsOption.AnnounceProgress));

        LanguageNote.Text = Ar.Settings.Language.Note;

        UpdatesHeading.Text = Ar.Settings.Section.Updates;
        var currentVersion = GitHubUpdateService.FormatVersion(GitHubUpdateService.CurrentVersion);
        var editionLabel = GitHubUpdateService.EditionLabel(GitHubUpdateService.DetectEdition());
        VersionInfoText.Text = Strings.Format(Ar.Settings.Updates.Current, Bidi.Isolate(currentVersion), editionLabel);

        CheckUpdatesButton.Content = Ar.Settings.Updates.Check;
        AutomationProperties.SetName(CheckUpdatesButton, Ar.Settings.Updates.Check);
        AutomationProperties.SetHelpText(CheckUpdatesButton, Ar.Settings.Updates.CheckHelp);
        AutomationProperties.SetAcceleratorKey(CheckUpdatesButton, "Ctrl+U");
        CheckUpdatesButton.IsEnabled = _updates is not null;

        ResetButton.Content = Ar.Settings.Reset;
        AutomationProperties.SetName(ResetButton, Ar.Settings.Reset);
        AutomationProperties.SetHelpText(ResetButton, Ar.Settings.ResetConfirm.Body);
    }

    private void Wire()
    {
        StartSectionBox.SelectionChanged += (_, _) => OnStartSectionChanged();
        RetentionBox.SelectionChanged += (_, _) => OnRetentionChanged();

        NotificationsBox.Checked += (_, _) => OnNotificationsChanged(true);
        NotificationsBox.Unchecked += (_, _) => OnNotificationsChanged(false);

        AnnounceProgressBox.Checked += (_, _) => OnAnnounceProgressChanged(true);
        AnnounceProgressBox.Unchecked += (_, _) => OnAnnounceProgressChanged(false);

        CheckUpdatesButton.Click += (_, _) => _ = CheckForUpdatesAsync();
        ResetButton.Click += (_, _) => _ = ResetAsync();
    }

    /// <summary>
    /// Fills every control from the settings file. Called when the screen opens and again after a failed
    /// save, where it is what puts the control back on the value that is actually stored.
    /// </summary>
    private void Refresh()
    {
        _updating = true;

        try
        {
            StartSectionBox.Items.Clear();
            foreach (var choice in _startSections)
            {
                StartSectionBox.Items.Add(choice.Name);
            }

            StartSectionBox.SelectedIndex = IndexOfStartSection(
                SettingsText.ResolveStartSection(_settings.StartSection, _startSections));

            FillRetention();

            NotificationsBox.IsChecked = _settings.WindowsNotifications;
            AnnounceProgressBox.IsChecked = _settings.AnnounceProgress;

            UpdateNames();
        }
        finally
        {
            _updating = false;
        }
    }

    /// <summary>
    /// Fills the retention picker with the choices, plus the stored number when a hand-edited file holds
    /// one that is not among them. The picker must show what is actually stored: a row whose name and
    /// whose list disagree is a row a reader cannot trust.
    /// </summary>
    private void FillRetention()
    {
        var stored = _settings.LogRetentionDays;

        _retentionItems.Clear();
        _retentionItems.AddRange(SettingsText.LogRetentionChoices);

        if (!_retentionItems.Contains(stored))
        {
            _retentionItems.Add(stored);
            _retentionItems.Sort();
        }

        RetentionBox.Items.Clear();

        foreach (var days in _retentionItems)
        {
            RetentionBox.Items.Add(SettingsText.RetentionState(days));
        }

        RetentionBox.SelectedIndex = _retentionItems.IndexOf(stored);
    }

    /// <summary>Rewrites every automation name so it states the value the control now holds.</summary>
    private void UpdateNames()
    {
        var start = SettingsText.ResolveStartSection(_settings.StartSection, _startSections);

        AutomationProperties.SetName(
            StartSectionBox,
            SettingsText.Row(SettingsOption.StartSection, start.Name));

        AutomationProperties.SetName(
            RetentionBox,
            SettingsText.Row(SettingsOption.LogRetentionDays, SettingsText.RetentionState(_settings.LogRetentionDays)));

        AutomationProperties.SetName(
            NotificationsBox,
            SettingsText.Row(SettingsOption.WindowsNotifications, SettingsText.EnabledState(_settings.WindowsNotifications)));

        AutomationProperties.SetName(
            AnnounceProgressBox,
            SettingsText.Row(SettingsOption.AnnounceProgress, SettingsText.EnabledState(_settings.AnnounceProgress)));
    }

    private int IndexOfStartSection(StartSectionChoice choice)
    {
        for (var index = 0; index < _startSections.Count; index++)
        {
            if (string.Equals(_startSections[index].ScreenId, choice.ScreenId, StringComparison.Ordinal))
            {
                return index;
            }
        }

        return 0;
    }

    private void OnStartSectionChanged()
    {
        if (_updating)
        {
            return;
        }

        _ = SaveStartSectionAsync();
    }

    private void OnRetentionChanged()
    {
        if (_updating)
        {
            return;
        }

        _ = SaveRetentionAsync();
    }

    private void OnNotificationsChanged(bool enabled)
    {
        if (_updating)
        {
            return;
        }

        _ = SaveNotificationsAsync(enabled);
    }

    private void OnAnnounceProgressChanged(bool enabled)
    {
        if (_updating)
        {
            return;
        }

        _ = SaveAnnounceProgressAsync(enabled);
    }

    private async Task SaveStartSectionAsync()
    {
        var index = StartSectionBox.SelectedIndex;

        if (index < 0 || index >= _startSections.Count)
        {
            return;
        }

        var choice = _startSections[index];

        // Picking the value that is already stored is not a change: nothing is written and nothing is
        // said, so arrowing back onto the current item cannot produce a second announcement.
        if (string.Equals(choice.ScreenId, _settings.StartSection, StringComparison.Ordinal))
        {
            return;
        }

        await _settings.SetStartSectionAsync(choice.ScreenId, CancellationToken.None).ConfigureAwait(true);
        Report(SettingsOption.StartSection, choice.Name);
    }

    private async Task SaveRetentionAsync()
    {
        var index = RetentionBox.SelectedIndex;

        if (index < 0 || index >= _retentionItems.Count)
        {
            return;
        }

        var days = _retentionItems[index];

        if (days == _settings.LogRetentionDays)
        {
            return;
        }

        await _settings.SetLogRetentionDaysAsync(days, CancellationToken.None).ConfigureAwait(true);
        Report(SettingsOption.LogRetentionDays, SettingsText.RetentionState(days));
    }

    private async Task SaveNotificationsAsync(bool enabled)
    {
        await _settings.SetWindowsNotificationsAsync(enabled, CancellationToken.None).ConfigureAwait(true);
        Report(SettingsOption.WindowsNotifications, SettingsText.EnabledState(enabled));
    }

    private async Task SaveAnnounceProgressAsync(bool enabled)
    {
        await _settings.SetAnnounceProgressAsync(enabled, CancellationToken.None).ConfigureAwait(true);

        if (!_settings.LastSaveFailed)
        {
            // The panes read this the moment they report a milestone, so the switch is live for the rest
            // of the session and not only from the next start.
            ProgressPane.AnnounceMilestones = enabled;
        }

        Report(SettingsOption.AnnounceProgress, SettingsText.EnabledState(enabled));
    }

    /// <summary>
    /// Says what happened in one sentence. On success the name and the new value are announced politely.
    /// On failure the controls go back to the stored values, the failure is logged, and the sentence is
    /// announced assertively, because a setting the user believes he changed and did not is a trap.
    /// </summary>
    private void Report(SettingsOption option, string state)
    {
        if (_settings.LastSaveFailed)
        {
            _logger.Warning(LogOperations.SettingsSave, LogMessages.SettingsNotSaved);
            Refresh();
            AnnouncementRequested?.Invoke(
                this,
                new AnnouncementRequest(SettingsText.SaveFailed(option), AnnouncementPriority.Assertive));
            return;
        }

        UpdateNames();
        AnnouncementRequested?.Invoke(
            this,
            new AnnouncementRequest(SettingsText.Saved(option, state), AnnouncementPriority.Polite));
    }

    private async Task ResetAsync()
    {
        var confirmed = ConfirmDialog.Ask(
            Window.GetWindow(this),
            Ar.Settings.ResetConfirm.Title,
            Ar.Settings.ResetConfirm.Body,
            Ar.Settings.ResetConfirm.Yes);

        if (!confirmed)
        {
            return;
        }

        await _settings.SetStartSectionAsync(null, CancellationToken.None).ConfigureAwait(true);
        await _settings.SetWindowsNotificationsAsync(true, CancellationToken.None).ConfigureAwait(true);
        await _settings.SetAnnounceProgressAsync(true, CancellationToken.None).ConfigureAwait(true);
        await _settings.SetLogRetentionDaysAsync(JsonAppSettings.DefaultLogRetentionDays, CancellationToken.None)
            .ConfigureAwait(true);

        Refresh();

        if (_settings.LastSaveFailed)
        {
            _logger.Warning(LogOperations.SettingsSave, LogMessages.SettingsNotSaved);
            AnnouncementRequested?.Invoke(
                this,
                new AnnouncementRequest(SettingsText.ResetFailed(), AnnouncementPriority.Assertive));
            return;
        }

        ProgressPane.AnnounceMilestones = _settings.AnnounceProgress;
        AnnouncementRequested?.Invoke(
            this,
            new AnnouncementRequest(SettingsText.ResetDone(), AnnouncementPriority.Polite));
    }

    private async Task CheckForUpdatesAsync()
    {
        if (_updates is null || _checkingUpdates)
        {
            return;
        }

        _checkingUpdates = true;
        CheckUpdatesButton.IsEnabled = false;
        UpdateStatusText.Text = Ar.Update.Status.Checking;
        AnnouncementRequested?.Invoke(this, new AnnouncementRequest(Ar.Update.Status.Checking, AnnouncementPriority.Polite));

        try
        {
            var result = await _updates
                .CheckForUpdateAsync(GitHubUpdateService.CurrentVersion, GitHubUpdateService.DetectEdition(), CancellationToken.None)
                .ConfigureAwait(true);

            var status = result.StatusArguments.Count == 0
                ? Strings.Get(result.StatusKey)
                : Strings.FormatKey(result.StatusKey, result.StatusArguments.ToArray());

            UpdateStatusText.Text = status;
            AnnouncementRequested?.Invoke(
                this,
                new AnnouncementRequest(status, result.Succeeded ? AnnouncementPriority.Polite : AnnouncementPriority.Assertive));

            if (result.Succeeded && result.IsUpdateAvailable)
            {
                var launched = UpdateDialog.Show(Window.GetWindow(this), _updates, result);
                if (launched)
                {
                    Application.Current?.Shutdown();
                }
            }
        }
        finally
        {
            _checkingUpdates = false;
            CheckUpdatesButton.IsEnabled = _updates is not null;
        }
    }
}
