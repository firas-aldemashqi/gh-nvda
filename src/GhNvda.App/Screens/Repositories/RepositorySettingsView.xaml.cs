using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using GhNvda.App.Controls;
using GhNvda.App.Shell;
using GhNvda.Contracts.Abstractions;
using GhNvda.Contracts.Formatting;
using GhNvda.Contracts.Localization;
using GhNvda.Contracts.Models;
using GhNvda.Contracts.Navigation;
using GhNvda.Services.Repositories;

namespace GhNvda.App.Screens.Repositories;

/// <summary>
/// One repository's settings: the description a reader sees under its name, whether it is private, and the
/// topics that put it in front of people looking for it.
///
/// Why the topics are edited here and written with the save button: GitHub replaces the whole topic list
/// in one call, so a topic added on its own would be a second write the reader did not ask for. The list
/// on screen is the list the save writes, which is also why removing a topic is one keystroke and not a
/// request.
///
/// Nothing is written until the save button is chosen and the question answered, and the question says
/// which direction the visibility goes, because making a repository public is the one change here that
/// other people notice.
/// </summary>
public partial class RepositorySettingsView : UserControl, IScreen
{
    private readonly ScreenContext _context;
    private readonly RepositorySettingsParameter _repository;
    private readonly List<string> _topics = new();
    private readonly List<string> _originalTopics = new();
    private RepositorySummary? _current;
    private bool _busy;

    /// <summary>Creates the screen for one repository.</summary>
    public RepositorySettingsView(ScreenContext context, RepositorySettingsParameter repository)
    {
        _context = context;
        _repository = repository;

        InitializeComponent();

        HeadingText.Text = Ar.Repo.Write.Settings.Title;
        RepositoryLineText.Text = Strings.Format(Ar.Release.List.Repository, Bidi.Isolate(repository.FullName));

        DescriptionLabel.Text = Ar.Repo.Detail.Description;
        AutomationProperties.SetName(DescriptionBox, Ar.Repo.Detail.Description);
        AutomationProperties.SetHelpText(DescriptionBox, Ar.Repo.Write.Settings.DescriptionHint);

        VisibilityLabel.Text = Ar.Repo.Write.Settings.Visibility;
        AutomationProperties.SetName(VisibilityCombo, Ar.Repo.Write.Settings.Visibility);

        TopicsLabel.Text = Ar.Repo.Write.Settings.TopicsLabel;
        AutomationProperties.SetName(TopicList, Ar.Repo.Write.Settings.TopicsLabel);
        AutomationProperties.SetHelpText(TopicList, Ar.Repo.Write.Settings.TopicsHint);

        AddTopicButton.Content = Ar.Repo.Write.Settings.TopicAdd;
        AutomationProperties.SetName(AddTopicButton, Ar.Repo.Write.Settings.TopicAdd);

        RemoveTopicButton.Content = Ar.Repo.Write.Settings.TopicRemove;
        AutomationProperties.SetName(RemoveTopicButton, Ar.Repo.Write.Settings.TopicRemove);
        RemoveTopicButton.IsEnabled = false;

        SaveButton.Content = Ar.Repo.Write.Settings.Save;
        AutomationProperties.SetName(SaveButton, Ar.Repo.Write.Settings.Save);

        CollaboratorsButton.Content = Ar.Repo.Write.Settings.Collaborators;
        AutomationProperties.SetName(CollaboratorsButton, Ar.Repo.Write.Settings.Collaborators);

        HintText.Text = Ar.Repo.Write.Settings.TopicsHint;
        AutomationProperties.SetName(TopicsStatusPane, Ar.Repo.Write.Settings.TopicsLabel);
        AutomationProperties.SetName(StatusPane, Ar.A11y.Landmark.Status);

        // The two states GitHub offers for a repository a person owns. Internal exists only on an
        // enterprise account, so offering it here would be a choice that fails for everyone else.
        VisibilityCombo.Items.Add(new VisibilityChoice(false, Ar.Repo.List.Visibility.Public));
        VisibilityCombo.Items.Add(new VisibilityChoice(true, Ar.Repo.List.Visibility.Private));
        VisibilityCombo.SelectedIndex = 0;

        TopicList.SelectionChanged += (_, _) =>
            RemoveTopicButton.IsEnabled = TopicList.SelectedItem is string;

        AddTopicButton.Click += (_, _) => AddTopic();
        RemoveTopicButton.Click += (_, _) => RemoveTopic();
        SaveButton.Click += (_, _) => _ = SaveAsync();
        CollaboratorsButton.Click += (_, _) => OpenCollaborators();
    }

    /// <inheritdoc />
    public event EventHandler<AnnouncementRequest>? AnnouncementRequested;

    /// <inheritdoc />
    public string ScreenId => ScreenIds.RepositorySettings;

    /// <inheritdoc />
    public string AccessibleName => Ar.Repo.Write.Settings.Screen;

    /// <inheritdoc />
    public UIElement View => this;

    /// <summary>No shortcut saves: the button is the only way anything is written.</summary>
    public IReadOnlyDictionary<KeyGesture, string> Shortcuts { get; } = new Dictionary<KeyGesture, string>();

    /// <inheritdoc />
    public Task LoadAsync(CancellationToken ct)
    {
        if (_context.IsDemoSession)
        {
            ShowDemoState();
            return Task.CompletedTask;
        }

        return LoadSettingsAsync(ct);
    }

    private async Task LoadSettingsAsync(CancellationToken ct)
    {
        ShowStatus(Ar.Repo.Write.Settings.Loading);
        SaveButton.IsEnabled = false;

        RepositorySummary? repository;

        try
        {
            repository = await _context.Runner
                .RunAsync(
                    RepositoryOperations.Settings,
                    token => _context.Repositories.GetRepositoryAsync(_repository.Owner, _repository.Name, token),
                    ct)
                .ConfigureAwait(true);
        }
        catch (GitHubException failure)
        {
            ShowFailure(failure);
            return;
        }
        catch (OperationCanceledException)
        {
            ShowStatus(Ar.Device.Cancelled);
            return;
        }

        if (repository is null)
        {
            ShowStatus(Ar.Repo.Detail.Error.NotFound);
            Announce(Ar.Repo.Detail.Error.NotFound, assertive: true);
            return;
        }

        _current = repository;
        DescriptionBox.Text = repository.Description ?? string.Empty;
        VisibilityCombo.SelectedIndex = repository.IsPrivate ? 1 : 0;

        // The topics are a second request, and its failure is its own state: the description and the
        // visibility are still editable and still save, and the screen says which part is missing instead
        // of showing an empty topic list as if the repository had none.
        try
        {
            var topics = await _context.Runner
                .RunAsync(
                    RepositoryOperations.Settings,
                    token => _context.RepositoryWrites.GetTopicsAsync(_repository.Owner, _repository.Name, token),
                    ct)
                .ConfigureAwait(true);

            _topics.Clear();
            _topics.AddRange(topics);
            _originalTopics.Clear();
            _originalTopics.AddRange(topics);
            FillTopics();
        }
        catch (GitHubException failure)
        {
            var message = Ar.Repo.Write.Settings.TopicsFailed;
            ShowStatus(message);
            ShowTopicsStatus(message);
            Announce(message, assertive: true);
            ErrorDialog.Show(Window.GetWindow(this), failure.Error);
            SaveButton.IsEnabled = true;
            return;
        }
        catch (OperationCanceledException)
        {
            ShowStatus(Ar.Device.Cancelled);
            SaveButton.IsEnabled = true;
            return;
        }

        var loaded = RepositoryWriteText.TopicCount(_topics.Count);
        ShowStatus(loaded);
        ShowTopicsStatus(_topics.Count == 0
            ? Ar.Repo.Write.Settings.TopicEmpty
            : string.Join(Ar.Common.List.Separator + " ", _topics));
        Announce(loaded, assertive: false);

        SaveButton.IsEnabled = true;
    }

    private void ShowFailure(GitHubException failure)
    {
        var message = ErrorText.Body(failure.Error);
        ShowStatus(message);
        Announce(message, assertive: true);
        ErrorDialog.Show(Window.GetWindow(this), failure.Error);
    }

    private void AddTopic()
    {
        if (_busy)
        {
            return;
        }

        var topic = InputDialog.Ask(
            Window.GetWindow(this),
            Ar.Repo.Write.Settings.TopicsLabel,
            Ar.Repo.Write.Settings.TopicPrompt);

        if (topic is null)
        {
            return;
        }

        var trimmed = topic.Trim();

        if (!RepositoryWriteText.IsUsableTopic(trimmed))
        {
            ShowTopicsStatus(Ar.Repo.Write.Settings.TopicInvalid);
            Announce(Ar.Repo.Write.Settings.TopicInvalid, assertive: true);
            return;
        }

        if (_topics.Contains(trimmed, StringComparer.OrdinalIgnoreCase))
        {
            ShowTopicsStatus(Ar.Repo.Write.Settings.TopicDuplicate);
            Announce(Ar.Repo.Write.Settings.TopicDuplicate, assertive: false);
            return;
        }

        _topics.Add(trimmed);
        FillTopics();

        var added = Strings.Format(Ar.Repo.Write.Settings.TopicAdded, Bidi.Isolate(trimmed));
        ShowTopicsStatus(added);
        Announce(added, assertive: false);
    }

    private void RemoveTopic()
    {
        if (_busy || TopicList.SelectedItem is not string topic)
        {
            return;
        }

        _topics.Remove(topic);
        FillTopics();

        var removed = Strings.Format(Ar.Repo.Write.Settings.TopicRemoved, Bidi.Isolate(topic));
        ShowTopicsStatus(removed);
        Announce(removed, assertive: false);
    }

    private async Task SaveAsync()
    {
        if (_busy || _context.IsDemoSession || _current is null)
        {
            return;
        }

        var isPrivate = (VisibilityCombo.SelectedItem as VisibilityChoice)?.IsPrivate ?? _current.IsPrivate;
        var change = new RepositorySettingsChange(DescriptionBox.Text, isPrivate, _topics.ToList());

        if (!HasChanges(change))
        {
            ShowStatus(Ar.Repo.Write.Settings.NoChanges);
            Announce(Ar.Repo.Write.Settings.NoChanges, assertive: false);
            return;
        }

        var confirmed = ConfirmDialog.Ask(
            Window.GetWindow(this),
            Ar.Repo.Write.Settings.Title,
            RepositoryWriteText.ConfirmSettings(change, change.IsPrivate != _current.IsPrivate),
            Ar.Repo.Write.Settings.Save);

        if (!confirmed)
        {
            SaveButton.Focus();
            return;
        }

        _busy = true;
        SetFormEnabled(false);
        ShowStatus(Ar.Repo.Write.Sending);

        try
        {
            var saved = await _context.Runner
                .RunAsync(
                    RepositoryOperations.Settings,
                    token => _context.RepositoryWrites.UpdateSettingsAsync(_repository.Owner, _repository.Name, change, token),
                    CancellationToken.None)
                .ConfigureAwait(true);

            _current = saved;
            DescriptionBox.Text = saved.Description ?? string.Empty;
            VisibilityCombo.SelectedIndex = saved.IsPrivate ? 1 : 0;

            ShowStatus(Ar.Repo.Write.Settings.Saved);
            Announce(Ar.Repo.Write.Settings.Saved, assertive: true);
        }
        catch (GitHubException failure)
        {
            var message = ErrorText.Body(failure.Error);
            ShowStatus(message);
            Announce(message, assertive: true);
            ErrorDialog.Show(Window.GetWindow(this), failure.Error);
        }
        catch (OperationCanceledException)
        {
            ShowStatus(Ar.Device.Cancelled);
        }
        finally
        {
            _busy = false;
            SetFormEnabled(true);
        }
    }

    /// <summary>True when the form would write something different from what the repository has now.</summary>
    private bool HasChanges(RepositorySettingsChange change)
    {
        if (_current is null)
        {
            return false;
        }

        if (!string.Equals(change.Description ?? string.Empty, _current.Description ?? string.Empty, StringComparison.Ordinal))
        {
            return true;
        }

        if (change.IsPrivate != _current.IsPrivate)
        {
            return true;
        }

        // The topics are written by the same save, so a change to them alone is a change. The comparison
        // ignores order and case, which is what GitHub does with a topic list.
        var current = _originalTopics.OrderBy(topic => topic, StringComparer.OrdinalIgnoreCase);
        var next = change.Topics.OrderBy(topic => topic, StringComparer.OrdinalIgnoreCase);

        return !current.SequenceEqual(next, StringComparer.OrdinalIgnoreCase);
    }

    private void FillTopics()
    {
        TopicList.Items.Clear();

        foreach (var topic in _topics)
        {
            TopicList.Items.Add(topic);
        }

        RemoveTopicButton.IsEnabled = TopicList.Items.Count > 0 && TopicList.SelectedItem is string;
    }

    private void OpenCollaborators()
    {
        var entry = new NavigationEntry(
            ScreenIds.RepositoryCollaborators,
            ShellRegionId.Detail,
            Ar.Repo.Write.Collab.Title,
            new RepositorySettingsParameter(_repository.Owner, _repository.Name));

        _ = _context.Navigate(entry);
    }

    private void SetFormEnabled(bool enabled)
    {
        DescriptionBox.IsEnabled = enabled;
        VisibilityCombo.IsEnabled = enabled;
        TopicList.IsEnabled = enabled;
        AddTopicButton.IsEnabled = enabled;
        RemoveTopicButton.IsEnabled = enabled && TopicList.SelectedItem is string;
        SaveButton.IsEnabled = enabled;
        CollaboratorsButton.IsEnabled = enabled;
    }

    private void ShowDemoState()
    {
        SetFormEnabled(false);
        HintText.Text = Ar.Repo.Write.Settings.Demo;
        ShowStatus(Ar.Repo.Write.Settings.Demo);
        Announce(Ar.Repo.Write.Settings.Demo, assertive: false);
    }

    private void ShowStatus(string text) => StatusPane.SetReadableText(text);

    private void ShowTopicsStatus(string text) => TopicsStatusPane.SetReadableText(text);

    private void Announce(string text, bool assertive) =>
        AnnouncementRequested?.Invoke(
            this,
            new AnnouncementRequest(text, assertive ? AnnouncementPriority.Assertive : AnnouncementPriority.Polite));

    /// <summary>One visibility the form offers: the flag GitHub takes, and the Arabic word it reads as.</summary>
    private sealed record VisibilityChoice(bool IsPrivate, string Label)
    {
        public override string ToString() => Label;
    }
}
