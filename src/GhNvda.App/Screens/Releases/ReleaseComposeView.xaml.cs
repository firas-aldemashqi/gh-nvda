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
using GhNvda.Services.Releases;

namespace GhNvda.App.Screens.Releases;

/// <summary>
/// The form that creates a release and the form that edits one, because they are the same five facts.
///
/// Why the tag is fixed on an edit: a tag is what a build script and a saved link point at, so moving it
/// from a form is the kind of change that breaks something a person cannot see from here. Editing keeps
/// the tag and changes the name, the notes and the two flags, and the screen says so instead of leaving a
/// box that looks editable.
///
/// Nothing is sent until the button is chosen and the question is answered, and the question states what
/// the two flags mean for this release: a draft does not notify anyone, and a pre-release is not what a
/// reader is pointed at. Those are the two facts a person is most likely to get wrong here.
/// </summary>
public partial class ReleaseComposeView : UserControl, IScreen
{
    private readonly ScreenContext _context;
    private readonly ReleaseComposeParameter _release;
    private bool _busy;

    /// <summary>Creates the form for one repository, in create mode or in edit mode.</summary>
    public ReleaseComposeView(ScreenContext context, ReleaseComposeParameter release)
    {
        _context = context;
        _release = release;

        InitializeComponent();

        HeadingText.Text = release.IsEdit ? Ar.Release.Write.Edit.Title : Ar.Release.Write.New.Title;
        RepositoryLineText.Text = ReleaseText.RepositoryLine(release.FullName);

        TagLabel.Text = Ar.Release.Write.Tag.Label;
        AutomationProperties.SetName(TagBox, Ar.Release.Write.Tag.Label);
        AutomationProperties.SetHelpText(
            TagBox,
            release.IsEdit ? Ar.Release.Write.Tag.Fixed : Ar.Release.Write.Tag.Hint);

        NameLabel.Text = Ar.Release.Write.Name.Label;
        AutomationProperties.SetName(NameBox, Ar.Release.Write.Name.Label);
        AutomationProperties.SetHelpText(NameBox, Ar.Release.Write.Name.Hint);

        BodyLabel.Text = Ar.Release.List.Notes.Title;
        AutomationProperties.SetName(BodyBox, Ar.Release.List.Notes.Title);
        AutomationProperties.SetHelpText(BodyBox, Ar.Release.Write.Body.Hint);

        DraftCheck.Content = Ar.Release.Write.Draft;
        AutomationProperties.SetName(DraftCheck, Ar.Release.Write.Draft);

        PrereleaseCheck.Content = Ar.Release.Write.Prerelease;
        AutomationProperties.SetName(PrereleaseCheck, Ar.Release.Write.Prerelease);

        SubmitButton.Content = release.IsEdit ? Ar.Release.Write.Save : Ar.Release.Write.Create;
        AutomationProperties.SetName(SubmitButton, release.IsEdit ? Ar.Release.Write.Save : Ar.Release.Write.Create);

        HintText.Text = Ar.Release.Write.Form.Hint;
        AutomationProperties.SetName(StatusPane, Ar.A11y.Landmark.Status);

        // The form opens on what exists. An edit that opened empty would clear a release's notes the
        // moment it was saved, which is the one mistake a form like this must not invite.
        TagBox.Text = release.InitialTag;
        NameBox.Text = release.InitialName;
        BodyBox.Text = release.InitialBody;
        DraftCheck.IsChecked = release.IsDraft;
        PrereleaseCheck.IsChecked = release.IsPrerelease;

        if (release.IsEdit)
        {
            // A tag is what other people's scripts and saved links point at, so the box states it and
            // does not accept a change.
            TagBox.IsReadOnly = true;
            TagBox.IsTabStop = true;
        }

        SubmitButton.Click += (_, _) => _ = SubmitAsync();
    }

    /// <inheritdoc />
    public event EventHandler<AnnouncementRequest>? AnnouncementRequested;

    /// <inheritdoc />
    public string ScreenId => ScreenIds.ReleaseCompose;

    /// <inheritdoc />
    public string AccessibleName => _release.IsEdit ? Ar.Release.Write.Screen.Edit : Ar.Release.Write.Screen.Create;

    /// <inheritdoc />
    public UIElement View => this;

    /// <summary>
    /// No screen-level shortcut writes anything. The only way a release is created or saved is the button
    /// below the fields, so no key can send the form by accident.
    /// </summary>
    public IReadOnlyDictionary<KeyGesture, string> Shortcuts { get; } = new Dictionary<KeyGesture, string>();

    /// <inheritdoc />
    public Task LoadAsync(CancellationToken ct)
    {
        if (_context.IsDemoSession)
        {
            ShowDemoState();
            return Task.CompletedTask;
        }

        ShowStatus(Ar.Release.Write.Ready);
        return Task.CompletedTask;
    }

    private Task SubmitAsync() => _release.IsEdit ? SaveAsync() : CreateAsync();

    private async Task CreateAsync()
    {
        if (_busy || _context.IsDemoSession)
        {
            return;
        }

        var tag = TagBox.Text.Trim();

        if (tag.Length == 0)
        {
            ShowStatus(Ar.Release.Write.NoTag);
            Announce(Ar.Release.Write.NoTag, assertive: true);
            TagBox.Focus();
            return;
        }

        if (!ReleaseWriteText.IsUsableTag(tag))
        {
            ShowStatus(Ar.Release.Write.Tag.Invalid);
            Announce(Ar.Release.Write.Tag.Invalid, assertive: true);
            TagBox.Focus();
            return;
        }

        var draft = new NewReleaseDraft(
            tag,
            NameBox.Text,
            BodyBox.Text,
            DraftCheck.IsChecked == true,
            PrereleaseCheck.IsChecked == true);

        var confirmed = ConfirmDialog.Ask(
            Window.GetWindow(this),
            Ar.Release.Write.CreateTitle,
            ReleaseWriteText.ConfirmCreate(draft, _release.FullName),
            Ar.Release.Write.Create);

        if (!confirmed)
        {
            SubmitButton.Focus();
            return;
        }

        _busy = true;
        SetFormEnabled(false);
        ShowStatus(Ar.Release.Write.Sending);

        try
        {
            var created = await _context.Runner
                .RunAsync(
                    ReleaseOperations.Create,
                    token => _context.ReleaseWrites.CreateAsync(_release.Owner, _release.Name, draft, token),
                    CancellationToken.None)
                .ConfigureAwait(true);

            var sentence = ReleaseWriteText.Created(created, _release.FullName);
            Announce(sentence, assertive: true);

            // The release that exists is opened, so the reader hears what actually landed on GitHub
            // rather than what the form asked for.
            await _context.Navigate(new NavigationEntry(
                ScreenIds.ReleaseDetail,
                ShellRegionId.Detail,
                Strings.Format(Ar.Release.Detail.Title, Bidi.Isolate(created.TagName)),
                new ReleaseDetailParameter(_release.Owner, _release.Name, created.TagName))).ConfigureAwait(true);
        }
        catch (GitHubException failure)
        {
            ShowFailure(failure);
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

    private async Task SaveAsync()
    {
        if (_busy || _context.IsDemoSession)
        {
            return;
        }

        var changes = new ReleaseChanges(
            NameBox.Text,
            BodyBox.Text,
            DraftCheck.IsChecked == true,
            PrereleaseCheck.IsChecked == true);

        if (!HasChanges(changes))
        {
            // Nothing is sent: a save that would write the values that are already there is a request
            // nobody needed, and on a draft it would also publish it by accident.
            ShowStatus(Ar.Release.Write.NoChanges);
            Announce(Ar.Release.Write.NoChanges, assertive: false);
            return;
        }

        var confirmed = ConfirmDialog.Ask(
            Window.GetWindow(this),
            Ar.Release.Write.Edit.Title,
            ReleaseWriteText.ConfirmUpdate(changes, _release.InitialName.Length > 0 ? _release.InitialName : _release.InitialTag, _release.FullName, _release.IsDraft),
            Ar.Release.Write.Save);

        if (!confirmed)
        {
            SubmitButton.Focus();
            return;
        }

        _busy = true;
        SetFormEnabled(false);
        ShowStatus(Ar.Release.Write.Sending);

        try
        {
            var updated = await _context.Runner
                .RunAsync(
                    ReleaseOperations.Update,
                    token => _context.ReleaseWrites.UpdateAsync(_release.Owner, _release.Name, _release.ReleaseId, changes, token),
                    CancellationToken.None)
                .ConfigureAwait(true);

            var sentence = ReleaseWriteText.Updated(updated.DisplayName);
            Announce(sentence, assertive: true);

            // The tag cannot change on this form, so the detail screen is opened on the tag it opened
            // with rather than on one an edit reply might leave out.
            await _context.Navigate(new NavigationEntry(
                ScreenIds.ReleaseDetail,
                ShellRegionId.Detail,
                Strings.Format(Ar.Release.Detail.Title, Bidi.Isolate(_release.InitialTag)),
                new ReleaseDetailParameter(_release.Owner, _release.Name, _release.InitialTag))).ConfigureAwait(true);
        }
        catch (GitHubException failure)
        {
            ShowFailure(failure);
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

    /// <summary>True when the form would write something different from what the release has now.</summary>
    private bool HasChanges(ReleaseChanges changes) =>
        !string.Equals(changes.Name.Trim(), _release.InitialName.Trim(), StringComparison.Ordinal)
        || !string.Equals(changes.Body, _release.InitialBody, StringComparison.Ordinal)
        || changes.IsDraft != _release.IsDraft
        || changes.IsPrerelease != _release.IsPrerelease;

    private void ShowFailure(GitHubException failure)
    {
        var message = ErrorText.Body(failure.Error);
        ShowStatus(message);
        Announce(message, assertive: true);
        ErrorDialog.Show(Window.GetWindow(this), failure.Error);
        SubmitButton.Focus();
    }

    private void SetFormEnabled(bool enabled)
    {
        TagBox.IsEnabled = enabled;
        NameBox.IsEnabled = enabled;
        BodyBox.IsEnabled = enabled;
        DraftCheck.IsEnabled = enabled;
        PrereleaseCheck.IsEnabled = enabled;
        SubmitButton.IsEnabled = enabled;
    }

    private void ShowDemoState()
    {
        SetFormEnabled(false);
        HintText.Text = Ar.Release.Write.Demo;
        ShowStatus(Ar.Release.Write.Demo);
        Announce(Ar.Release.Write.Demo, assertive: false);
    }

    private void ShowStatus(string text) => StatusPane.SetReadableText(text);

    private void Announce(string text, bool assertive) =>
        AnnouncementRequested?.Invoke(
            this,
            new AnnouncementRequest(text, assertive ? AnnouncementPriority.Assertive : AnnouncementPriority.Polite));
}
