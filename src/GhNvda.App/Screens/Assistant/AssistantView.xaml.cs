using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using GhNvda.App.Controls;
using GhNvda.App.Shell;
using GhNvda.Contracts.Abstractions;
using GhNvda.Contracts.Formatting;
using GhNvda.Contracts.Localization;
using GhNvda.Services.Assistant;

namespace GhNvda.App.Screens.Assistant;

/// <summary>
/// The assistant screen: the transcript, the message field, send and stop, the three ready actions, and
/// the settings that belong to it until the settings screen lands.
///
/// What this screen deliberately does not do: it never sends anything the user did not ask for, it never
/// shows a provider's own error text, it never reads a key back, and it never updates the transcript per
/// token. A reply is announced once when it starts and once when it ends; the text lands in the pane
/// under the list, where a reader can take it as one block.
/// </summary>
public partial class AssistantView : UserControl, IScreen
{
    private readonly ScreenContext _context;
    private readonly AssistantSession _session;

    private CancellationTokenSource? _stream;
    private bool _busy;
    private bool _announcedStart;
    private bool _switchAsked;
    private bool _suppressProviderChange;

    /// <summary>Creates the screen over the assistant services the composition root built.</summary>
    public AssistantView(ScreenContext context)
    {
        _context = context;
        _session = context.Assistant;

        InitializeComponent();

        Localize();
        LoadSettingsIntoControls();
    }

    /// <inheritdoc />
    public event EventHandler<AnnouncementRequest>? AnnouncementRequested;

    /// <inheritdoc />
    public string ScreenId => ScreenIds.Assistant;

    /// <inheritdoc />
    public string AccessibleName => Ar.Assistant.Screen.Title;

    /// <inheritdoc />
    public UIElement View => this;

    /// <inheritdoc />
    public IReadOnlyDictionary<KeyGesture, string> Shortcuts { get; } = new Dictionary<KeyGesture, string>
    {
        [new KeyGesture(Key.Enter, ModifierKeys.Control)] = Ar.Assistant.Button.Send,
    };

    /// <inheritdoc />
    public Task LoadAsync(CancellationToken ct)
    {
        RefreshTranscript();
        RefreshActionButtons();
        ShowStatus(Ar.Assistant.Status.Ready);
        Announce(Ar.Assistant.Status.Ready);
        MaybeShowReview();

        return Task.CompletedTask;
    }

    /// <summary>
    /// The three-day reminder, shown once per period on open and only when something is granted. It
    /// changes no grant: one button opens the permissions dialog, the other restarts the period.
    /// </summary>
    private void MaybeShowReview()
    {
        var settings = _session.Settings;
        var now = DateTimeOffset.Now;

        if (!PermissionReview.IsDue(settings.Permissions, settings.PermissionsReviewedAt, now))
        {
            return;
        }

        var change = PermissionReviewDialog.Ask(Window.GetWindow(this), settings.Permissions);

        settings.PermissionsReviewedAt = now;
        _ = _session.SaveSettingsAsync(CancellationToken.None);

        if (change)
        {
            _ = OpenPermissionsAsync();
        }
    }

    /// <summary>The permissions dialog: the only place consent is given, and the gate enforces its answer.</summary>
    private async Task OpenPermissionsAsync()
    {
        var before = _session.Settings.Permissions;
        var after = AgentPermissionsDialog.Ask(Window.GetWindow(this), before);

        if (after is null)
        {
            ShowStatus(Ar.Agent.Status.Unchanged);
            Announce(Ar.Agent.Status.Unchanged);
            return;
        }

        _session.Settings.SetPermissions(after);
        await _session.SaveSettingsAsync(CancellationToken.None);

        var sentence = Strings.Format(Ar.Agent.Status.Changed, after.GrantedCount);
        ShowStatus(sentence);
        Announce(sentence);
    }

    /// <summary>
    /// Copilot needs its runtime before it can answer. The two sizes are read from the release at this
    /// moment, and nothing is fetched until the user says yes; a no puts the previous provider back and
    /// changes nothing.
    /// </summary>
    private async Task<bool> EnsureCopilotRuntimeAsync(CopilotRuntimeInstaller installer)
    {
        var sizes = await installer.MeasureAsync(CancellationToken.None);

        var download = sizes.Download is { } downloadBytes ? SizeText.Format(downloadBytes) : Ar.Assistant.Copilot.SizeUnknown;
        var installed = sizes.Installed is { } installedBytes ? SizeText.Format(installedBytes) : Ar.Assistant.Copilot.SizeUnknown;
        var question = Strings.Format(Ar.Assistant.Copilot.NeedsRuntime, download, installed);

        var yes = ConfirmDialog.Ask(
            Window.GetWindow(this),
            Ar.Assistant.Provider.Copilot,
            question,
            Ar.Agent.Button.Ok);

        if (!yes)
        {
            return false;
        }

        var progress = new Progress<CopilotRuntimeProgress>(report =>
        {
            if (report.Stage == CopilotRuntimeStage.Downloading)
            {
                ShowStatus(Strings.Format(Ar.Assistant.Copilot.Downloading, report.Percent));
            }
        });

        try
        {
            await installer.InstallAsync(progress, CancellationToken.None);
            ShowStatus(Ar.Assistant.Copilot.Installed);
            Announce(Ar.Assistant.Copilot.Installed);
            return true;
        }
        catch (Exception exception) when (exception is AiProviderException or OperationCanceledException or IOException)
        {
            ShowStatus(Ar.Assistant.Copilot.InstallFailed);
            Announce(Ar.Assistant.Copilot.InstallFailed, assertive: true);
            return false;
        }
    }

    /// <summary>Puts the provider selector back where it was, without re-entering the change handler.</summary>
    private void RevertProvider()
    {
        _suppressProviderChange = true;
        ProviderCombo.SelectedIndex = AiProviders.All.ToList().FindIndex(provider => provider.Id == _session.ActiveProvider);
        _suppressProviderChange = false;
    }

    private void Localize()
    {
        TitleText.Text = Ar.Assistant.Screen.Title;

        AutomationProperties.SetName(StatusPane, Ar.A11y.Landmark.Status);
        AutomationProperties.SetName(TranscriptList, Ar.Assistant.Transcript.Name);
        AutomationProperties.SetHelpText(TranscriptList, Ar.Assistant.Transcript.Hint);
        AutomationProperties.SetName(TurnPane, Ar.Assistant.Turn.Text.Name);
        AutomationProperties.SetName(MessageField, Ar.Assistant.Message.Label);
        AutomationProperties.SetHelpText(MessageField, Ar.Assistant.Message.Hint);

        SendButton.Content = Ar.Assistant.Button.Send;
        AutomationProperties.SetName(SendButton, Ar.Assistant.Button.Send);

        StopButton.Content = Ar.Assistant.Button.Stop;
        AutomationProperties.SetName(StopButton, Ar.Assistant.Button.Stop);
        StopButton.IsEnabled = false;

        ClearButton.Content = Ar.Assistant.Button.Clear;
        AutomationProperties.SetName(ClearButton, Ar.Assistant.Button.Clear);

        ExplainFileButton.Content = Ar.Assistant.Action.ExplainFile;
        AutomationProperties.SetName(ExplainFileButton, Ar.Assistant.Action.ExplainFile);

        SummarizeDiffButton.Content = Ar.Assistant.Action.SummarizeDiff;
        AutomationProperties.SetName(SummarizeDiffButton, Ar.Assistant.Action.SummarizeDiff);

        CommitMessageButton.Content = Ar.Assistant.Action.CommitMessage;
        AutomationProperties.SetName(CommitMessageButton, Ar.Assistant.Action.CommitMessage);

        SettingsExpander.Header = Ar.Assistant.Settings.Title;
        AutomationProperties.SetName(SettingsExpander, Ar.Assistant.Settings.Title);

        EnabledCheck.Content = Ar.Assistant.Settings.Enabled;
        AutomationProperties.SetName(EnabledCheck, Ar.Assistant.Settings.Enabled);

        PermissionsButton.Content = Ar.Agent.Button.Open;
        AutomationProperties.SetName(PermissionsButton, Ar.Agent.Button.Open);

        ProviderLabel.Text = Ar.Assistant.Settings.Provider;
        AutomationProperties.SetName(ProviderCombo, Ar.Assistant.Settings.Provider);

        MergeMarkerText.Text = Ar.Assistant.Settings.MergeMarker;
        ModelsLabel.Text = Ar.Assistant.Settings.ModelOrder;
        AutomationProperties.SetName(ModelsList, Ar.Assistant.Settings.ModelOrder);

        LoadModelsButton.Content = Ar.Assistant.Settings.LoadModels;
        AutomationProperties.SetName(LoadModelsButton, Ar.Assistant.Settings.LoadModels);

        MoveUpButton.Content = Ar.Assistant.Settings.MoveUp;
        AutomationProperties.SetName(MoveUpButton, Ar.Assistant.Settings.MoveUp);

        MoveDownButton.Content = Ar.Assistant.Settings.MoveDown;
        AutomationProperties.SetName(MoveDownButton, Ar.Assistant.Settings.MoveDown);

        AutomationProperties.SetName(KeyStatusPane, Ar.Assistant.Key.Label);
        AutomationProperties.SetName(KeyField, Ar.Assistant.Key.Label);
        AutomationProperties.SetHelpText(KeyField, Ar.Assistant.Key.Hint);

        SaveKeyButton.Content = Ar.Assistant.Key.Save;
        AutomationProperties.SetName(SaveKeyButton, Ar.Assistant.Key.Save);

        RemoveKeyButton.Content = Ar.Assistant.Key.Remove;
        AutomationProperties.SetName(RemoveKeyButton, Ar.Assistant.Key.Remove);

        SendButton.Click += (_, _) => SendFromField();
        StopButton.Click += (_, _) => Stop();
        ClearButton.Click += (_, _) => ClearConversation();
        ExplainFileButton.Click += (_, _) => RunAction(AssistantActionKind.ExplainFile);
        SummarizeDiffButton.Click += (_, _) => RunAction(AssistantActionKind.SummarizeDiff);
        CommitMessageButton.Click += (_, _) => RunAction(AssistantActionKind.CommitMessage);
        LoadModelsButton.Click += (_, _) => _ = LoadModelsAsync();
        MoveUpButton.Click += (_, _) => MoveModel(-1);
        MoveDownButton.Click += (_, _) => MoveModel(1);
        SaveKeyButton.Click += (_, _) => _ = SaveKeyAsync();
        RemoveKeyButton.Click += (_, _) => _ = RemoveKeyAsync();
        EnabledCheck.Checked += (_, _) => _ = SetEnabledAsync(true);
        EnabledCheck.Unchecked += (_, _) => _ = SetEnabledAsync(false);
        ProviderCombo.SelectionChanged += (_, _) => _ = ProviderChangedAsync();
        PermissionsButton.Click += (_, _) => _ = OpenPermissionsAsync();
        TranscriptList.SelectionChanged += (_, _) => ShowSelectedTurn();
    }

    /// <summary>Fills the settings controls from what is stored, without asking any provider anything.</summary>
    private void LoadSettingsIntoControls()
    {
        var settings = _session.Settings;

        EnabledCheck.IsChecked = settings.Enabled;

        ProviderCombo.Items.Clear();

        foreach (var provider in AiProviders.All)
        {
            ProviderCombo.Items.Add(new ComboBoxItem { Content = provider.DisplayName, Tag = provider.Id });
        }

        ProviderCombo.SelectedIndex = AiProviders.All.ToList().FindIndex(provider => provider.Id == settings.ActiveProviderId);

        RefreshModels();
        RefreshKeyStatus();
        RefreshActionButtons();
    }

    private void RefreshModels()
    {
        var provider = _session.ActiveProvider;
        var selected = ModelsList.SelectedIndex;

        ModelsList.Items.Clear();

        foreach (var model in _session.Settings.ModelsFor(provider))
        {
            ModelsList.Items.Add(model);
        }

        if (ModelsList.Items.Count > 0)
        {
            ModelsList.SelectedIndex = selected >= 0 && selected < ModelsList.Items.Count ? selected : 0;
        }
    }

    private void RefreshKeyStatus()
    {
        var provider = _session.ActiveProvider;
        var info = AiProviders.Get(provider);

        if (provider == AiProviderId.None)
        {
            KeyStatusPane.SetReadableText(Ar.Assistant.Error.NoProvider);
            KeyField.IsEnabled = false;
            SaveKeyButton.IsEnabled = false;
            RemoveKeyButton.IsEnabled = false;
            return;
        }

        if (!info.AvailableInThisBuild)
        {
            KeyStatusPane.SetReadableText(AssistantText.Failure(new AiFailure(AiFailureKind.Unavailable), provider));
            KeyField.IsEnabled = false;
            SaveKeyButton.IsEnabled = false;
            RemoveKeyButton.IsEnabled = false;
            return;
        }

        if (!info.RequiresKey)
        {
            KeyStatusPane.SetReadableText(Ar.Assistant.Key.NotNeeded);
            KeyField.IsEnabled = false;
            SaveKeyButton.IsEnabled = false;
            RemoveKeyButton.IsEnabled = false;
            return;
        }

        var hasKey = _session.HasKey(provider);

        KeyStatusPane.SetReadableText(hasKey ? Ar.Assistant.Key.Configured : Ar.Assistant.Key.Missing);
        KeyField.IsEnabled = true;
        SaveKeyButton.IsEnabled = true;
        SaveKeyButton.Content = hasKey ? Ar.Assistant.Key.Replace : Ar.Assistant.Key.Save;
        AutomationProperties.SetName(SaveKeyButton, hasKey ? Ar.Assistant.Key.Replace : Ar.Assistant.Key.Save);
        RemoveKeyButton.IsEnabled = hasKey;
    }

    private void RefreshActionButtons()
    {
        var context = _context.CurrentAssistantContext();

        ExplainFileButton.IsEnabled = !_busy && AssistantActions.CanRun(AssistantActionKind.ExplainFile, context);
        SummarizeDiffButton.IsEnabled = !_busy && AssistantActions.CanRun(AssistantActionKind.SummarizeDiff, context);
        CommitMessageButton.IsEnabled = !_busy && AssistantActions.CanRun(AssistantActionKind.CommitMessage, context);
    }

    private void RefreshTranscript()
    {
        var selected = TranscriptList.SelectedIndex;

        TranscriptList.Items.Clear();

        foreach (var turn in _session.Turns)
        {
            TranscriptList.Items.Add(AssistantText.Row(turn));
        }

        if (TranscriptList.Items.Count == 0)
        {
            TurnPane.SetReadableText(Ar.Assistant.Transcript.Empty);
            return;
        }

        TranscriptList.SelectedIndex = selected >= 0 && selected < TranscriptList.Items.Count
            ? selected
            : TranscriptList.Items.Count - 1;
    }

    private void ShowSelectedTurn()
    {
        var index = TranscriptList.SelectedIndex;

        if (index < 0 || index >= _session.Turns.Count)
        {
            return;
        }

        TurnPane.SetReadableText(_session.Turns[index].Text);
    }

    private void SendFromField()
    {
        if (_busy)
        {
            return;
        }

        var text = MessageField.Text;
        MessageField.Clear();

        _ = SendAsync(text, null);
    }

    private async Task SendAsync(string text, AssistantContext? context)
    {
        if (_busy)
        {
            return;
        }

        BeginBusy();

        using var cts = new CancellationTokenSource();
        _stream = cts;

        try
        {
            ShowStatus(Ar.Assistant.Status.Sending);
            var result = await _session.SendAsync(text, context, OnDelta, cts.Token);
            await ApplyAsync(result, context);
        }
        finally
        {
            _stream = null;
            EndBusy();
        }
    }

    /// <summary>
    /// One text delta arrived. Nothing is drawn and nothing is announced per token: the first delta is
    /// the one moment worth a sentence, and the answer itself arrives in the pane when it is finished.
    /// </summary>
    private void OnDelta(string delta)
    {
        if (_announcedStart)
        {
            return;
        }

        _announcedStart = true;
        var sentence = AssistantText.Started(_session.ActiveProvider);
        ShowStatus(sentence);
        Announce(sentence);
    }

    private async Task ApplyAsync(AssistantTurnResult result, AssistantContext? context)
    {
        RefreshTranscript();
        RefreshActionButtons();
        ShowStatus(result.Message);

        switch (result.Outcome)
        {
            case AssistantOutcome.Completed:
            case AssistantOutcome.Stopped:
                ShowSelectedTurn();
                Announce(result.Message);
                return;

            case AssistantOutcome.OfferSwitch when result.SwitchTo is { } next && result.SwitchQuestion is { } question && !_switchAsked:
                _switchAsked = true;
                Announce(result.Message);

                var move = ConfirmDialog.Ask(
                    Window.GetWindow(this),
                    Ar.Assistant.Switch.Title,
                    question,
                    Ar.Assistant.Switch.Confirm);

                if (!move)
                {
                    var declined = AssistantText.SwitchDeclined(result.Provider);
                    ShowStatus(declined);
                    Announce(declined);
                    return;
                }

                await _session.SetProviderAsync(next, CancellationToken.None);
                LoadSettingsIntoControls();
                ShowStatus(AssistantText.SwitchDone(next));

                var again = await _session.ResendAsync(context, OnDelta, CancellationToken.None);
                await ApplyAsync(again, context);
                return;

            case AssistantOutcome.OfferSwitch:
                Announce(result.Message);
                return;

            case AssistantOutcome.Disabled:
            case AssistantOutcome.Empty:
                Announce(result.Message);
                return;

            default:
                Announce(result.Message, assertive: true);
                return;
        }
    }

    private void RunAction(AssistantActionKind kind)
    {
        if (_busy)
        {
            return;
        }

        var context = _context.CurrentAssistantContext();

        if (context is null || !AssistantActions.CanRun(kind, context))
        {
            ShowStatus(Ar.Assistant.Action.NoContext);
            Announce(Ar.Assistant.Action.NoContext);
            return;
        }

        // Said before anything is sent, so the user knows exactly what is about to leave the machine.
        var about = AssistantActions.About(kind, context, _session.ActiveProvider);
        ShowStatus(about);
        Announce(about, assertive: true);

        _ = SendAsync(AssistantActions.Instruction(kind), context);
    }

    private void Stop()
    {
        if (!_busy)
        {
            return;
        }

        _stream?.Cancel();
    }

    private void ClearConversation()
    {
        if (_busy)
        {
            return;
        }

        var cleared = ConfirmDialog.Ask(
            Window.GetWindow(this),
            Ar.Assistant.Button.Clear,
            Ar.Assistant.Transcript.Hint,
            Ar.Assistant.Button.Clear);

        if (!cleared)
        {
            return;
        }

        _session.Clear();
        RefreshTranscript();
        TurnPane.SetReadableText(Ar.Assistant.Transcript.Empty);
        ShowStatus(Ar.Assistant.Status.Cleared);
        Announce(Ar.Assistant.Status.Cleared);
    }

    private async Task LoadModelsAsync()
    {
        var provider = _session.ActiveProvider;
        var result = await _session.LoadModelsAsync(provider, CancellationToken.None);

        RefreshModels();

        string sentence;

        if (result.Ok)
        {
            sentence = AssistantText.ModelsLoaded(result.Count);
        }
        else if (result.Failure is { Kind: AiFailureKind.MissingKey or AiFailureKind.Unavailable } failure)
        {
            sentence = AssistantText.Failure(failure, provider);
        }
        else
        {
            sentence = Ar.Assistant.Settings.ModelsFailed;
        }

        ShowStatus(sentence);
        Announce(sentence, assertive: !result.Ok);
    }

    private void MoveModel(int delta)
    {
        var provider = _session.ActiveProvider;
        var index = ModelsList.SelectedIndex;

        if (index < 0)
        {
            return;
        }

        var moved = delta < 0
            ? _session.Settings.MoveModelUp(provider, index)
            : _session.Settings.MoveModelDown(provider, index);

        if (!moved)
        {
            return;
        }

        _ = _session.SaveSettingsAsync(CancellationToken.None);
        RefreshModels();
        ModelsList.SelectedIndex = Math.Clamp(index + delta, 0, ModelsList.Items.Count - 1);
    }

    private async Task SaveKeyAsync()
    {
        var key = KeyField.Password.Trim();

        if (key.Length == 0)
        {
            ShowStatus(Ar.Assistant.Key.Empty);
            return;
        }

        await _session.SaveKeyAsync(_session.ActiveProvider, key, CancellationToken.None);

        // The field is emptied as soon as the key is stored: the app keeps the key in one encrypted
        // file and nowhere else, and never reads it back onto the screen.
        KeyField.Clear();
        RefreshKeyStatus();
        ShowStatus(Ar.Assistant.Key.Saved);
        Announce(Ar.Assistant.Key.Saved);
    }

    private async Task RemoveKeyAsync()
    {
        await _session.RemoveKeyAsync(_session.ActiveProvider, CancellationToken.None);
        KeyField.Clear();
        RefreshKeyStatus();
        ShowStatus(Ar.Assistant.Key.Removed);
        Announce(Ar.Assistant.Key.Removed);
    }

    private async Task SetEnabledAsync(bool enabled)
    {
        await _session.SetEnabledAsync(enabled, CancellationToken.None);
        RefreshActionButtons();
    }

    private async Task ProviderChangedAsync()
    {
        if (_suppressProviderChange || _busy || ProviderCombo.SelectedItem is not ComboBoxItem { Tag: AiProviderId provider })
        {
            return;
        }

        if (provider == AiProviderId.Copilot
            && _session.CopilotInstaller is { } installer
            && !installer.IsInstalled
            && !await EnsureCopilotRuntimeAsync(installer))
        {
            RevertProvider();
            return;
        }

        await _session.SetProviderAsync(provider, CancellationToken.None);
        RefreshModels();
        RefreshKeyStatus();
    }

    private void BeginBusy()
    {
        _busy = true;
        _announcedStart = false;
        _switchAsked = false;
        SendButton.IsEnabled = false;
        StopButton.IsEnabled = true;
        RefreshActionButtons();
    }

    private void EndBusy()
    {
        _busy = false;
        SendButton.IsEnabled = true;
        StopButton.IsEnabled = false;
        RefreshActionButtons();
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
        {
            e.Handled = true;
            SendFromField();
        }
    }

    private void ShowStatus(string text) => StatusPane.SetReadableText(text);

    private void Announce(string text, bool assertive = false) =>
        AnnouncementRequested?.Invoke(
            this,
            new AnnouncementRequest(text, assertive ? AnnouncementPriority.Assertive : AnnouncementPriority.Polite));
}
