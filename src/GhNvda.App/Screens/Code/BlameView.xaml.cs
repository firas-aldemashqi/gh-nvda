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
using GhNvda.Services.Code;

namespace GhNvda.App.Screens.Code;

/// <summary>
/// One file, line by line, each line with the commit that last changed it: GitHub's blame, read as one
/// list of rows so a screen-reader user can hear a line's number, its commit, its author and its own text
/// in one place, and open that commit without losing the file.
///
/// A file the app cannot read whole is described by one Arabic sentence instead of a page of lines: the
/// blame of a binary or oversized file would be a list of numbers with nothing behind them.
/// </summary>
public partial class BlameView : UserControl, IScreen, IFocusTarget
{
    private readonly BlameParameter _parameter;

    /// <summary>Creates the screen for one file's blame.</summary>
    public BlameView(ScreenContext context, BlameParameter parameter)
    {
        Context = context;
        _parameter = parameter;

        InitializeComponent();

        TitleText.Text = Bidi.Isolate(FileName(parameter.Path));
        SectionTitleText.Text = Ar.Code.Blame.Lines;

        AutomationProperties.SetName(MetadataPane, Ar.Code.File.Metadata);
        AutomationProperties.SetHelpText(MetadataPane, Ar.Code.Blame.Hint.Read);
        AutomationProperties.SetName(LineList, Ar.Code.Blame.Lines);
        AutomationProperties.SetHelpText(LineList, Ar.Code.Blame.Hint.Open);
        AutomationProperties.SetName(StatusPane, Ar.A11y.Landmark.Status);

        LineList.SelectionChanged += OnSelectionChanged;
        LineList.KeyDown += OnListKeyDown;
    }

    /// <summary>The services this screen reads.</summary>
    private ScreenContext Context { get; }

    /// <inheritdoc />
    public event EventHandler<AnnouncementRequest>? AnnouncementRequested;

    /// <inheritdoc />
    public string ScreenId => ScreenIds.CodeBlame;

    /// <inheritdoc />
    public string AccessibleName => Ar.Code.Blame.Title;

    /// <inheritdoc />
    public UIElement View => this;

    /// <inheritdoc />
    public IReadOnlyDictionary<KeyGesture, string> Shortcuts { get; } = new Dictionary<KeyGesture, string>
    {
        [new KeyGesture(Key.R, ModifierKeys.Control)] = Ar.Common.Refresh,
        [new KeyGesture(Key.Enter)] = Ar.Code.Blame.Hint.Open,
    };

    /// <inheritdoc />
    public Task LoadAsync(CancellationToken ct)
    {
        if (Context.IsDemoSession)
        {
            ShowDemoState();
            return Task.CompletedTask;
        }

        return LoadBlameAsync(ct);
    }

    /// <inheritdoc />
    public bool FocusElement(string elementId)
    {
        if (string.IsNullOrEmpty(elementId) || !elementId.StartsWith("line:", StringComparison.Ordinal))
        {
            return false;
        }

        for (var index = 0; index < LineList.Items.Count; index++)
        {
            if (LineList.Items[index] is not BlameRow row
                || !string.Equals(CodeText.BlameLineFocusId(row.Line.Number), elementId, StringComparison.Ordinal))
            {
                continue;
            }

            LineList.SelectedIndex = index;
            LineList.ScrollIntoView(LineList.Items[index]);
            LineList.UpdateLayout();

            return LineList.ItemContainerGenerator.ContainerFromIndex(index) is ListBoxItem item
                ? item.Focus()
                : LineList.Focus();
        }

        return false;
    }

    private async Task LoadBlameAsync(CancellationToken ct)
    {
        MetadataPane.SetReadableText(Ar.Code.Blame.Loading);
        LineList.Items.Clear();
        ShowStatus(Ar.Code.Blame.Loading);

        try
        {
            var file = await Context.Runner
                .RunAsync(
                    CodeOperations.Blame,
                    token => Context.Code.GetBlameAsync(
                        _parameter.Owner,
                        _parameter.Name,
                        _parameter.Branch,
                        _parameter.Path,
                        token),
                    ct)
                .ConfigureAwait(true);

            if (file is null)
            {
                ShowNotFound();
                return;
            }

            ShowBlame(file);
        }
        catch (GitHubException failure) when (failure.Error.Kind == GitHubErrorKind.NotImplemented)
        {
            MetadataPane.SetReadableText(Ar.Error.NotImplemented.Body);
            ShowStatus(Ar.Error.NotImplemented.Body);
            AnnouncementRequested?.Invoke(this, new AnnouncementRequest(Ar.Error.NotImplemented.Body, AnnouncementPriority.Polite));
        }
        catch (GitHubException failure) when (failure.Error.Kind == GitHubErrorKind.NotFound)
        {
            ShowNotFound();
        }
        catch (GitHubException failure)
        {
            var message = ErrorText.Body(failure.Error);
            MetadataPane.SetReadableText(message);
            ShowStatus(message);
            AnnouncementRequested?.Invoke(this, new AnnouncementRequest(message, AnnouncementPriority.Assertive));
            ErrorDialog.Show(Window.GetWindow(this), failure.Error);
        }
        catch (OperationCanceledException)
        {
            ShowStatus(Ar.Device.Cancelled);
        }
    }

    private void ShowBlame(BlameFile file)
    {
        var metadata = new List<string>(CodeText.BlameMetadataLines(file));

        if (file.State != CodeFileState.Text)
        {
            metadata.Add(CodeText.StateSentence(file.State, file.ByteSize));
        }

        MetadataPane.SetReadableText(string.Join(Environment.NewLine, metadata));

        if (file.State != CodeFileState.Text)
        {
            ShowStatus(Ar.Code.Blame.NoText);
            AnnouncementRequested?.Invoke(this, new AnnouncementRequest(Ar.Code.Blame.NoText, AnnouncementPriority.Polite));
            return;
        }

        foreach (var line in file.Lines)
        {
            LineList.Items.Add(new BlameRow(line));
        }

        if (file.Lines.Count == 0)
        {
            ShowStatus(Ar.Code.Blame.Empty);
            AnnouncementRequested?.Invoke(this, new AnnouncementRequest(Ar.Code.Blame.Empty, AnnouncementPriority.Polite));
            return;
        }

        var loaded = Strings.Format(Ar.Code.Blame.Loaded, NumberText.Format(file.Lines.Count));
        ShowStatus(loaded);
        AnnouncementRequested?.Invoke(this, new AnnouncementRequest(loaded, AnnouncementPriority.Polite));

        LineList.SelectedIndex = 0;
    }

    private void ShowNotFound()
    {
        MetadataPane.SetReadableText(Ar.Code.Blame.Error.NotFound);
        LineList.Items.Clear();
        ShowStatus(Ar.Code.Blame.Error.NotFound);
        AnnouncementRequested?.Invoke(this, new AnnouncementRequest(Ar.Code.Blame.Error.NotFound, AnnouncementPriority.Assertive));
    }

    private void OnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (LineList.SelectedItem is not BlameRow row)
        {
            return;
        }

        ShowStatus(row.ToString());
        Context.RecordFocus(CodeText.BlameLineFocusId(row.Line.Number));
    }

    private void OnListKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || LineList.SelectedItem is not BlameRow row)
        {
            return;
        }

        e.Handled = true;

        var parameter = new CommitParameter(_parameter.Owner, _parameter.Name, row.Line.Sha);
        var entry = new NavigationEntry(ScreenIds.Commit, ShellRegionId.Detail, Ar.Code.Commit.Title, parameter);
        _ = Context.Navigate(entry);
    }

    private void ShowDemoState()
    {
        MetadataPane.SetReadableText(Ar.App.Demo.SignedOut);
        ShowStatus(Ar.App.Demo.SignedOut);
        AnnouncementRequested?.Invoke(this, new AnnouncementRequest(Ar.App.Demo.SignedOut, AnnouncementPriority.Polite));
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.R && (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
        {
            e.Handled = true;
            _ = LoadBlameAsync(CancellationToken.None);
        }
    }

    private void ShowStatus(string text) => StatusPane.SetReadableText(text);

    /// <summary>The file's own name: the last segment of its path, exactly as GitHub writes it.</summary>
    private static string FileName(string path)
    {
        var cut = path.LastIndexOf('/');
        return cut < 0 ? path : path[(cut + 1)..];
    }

    /// <summary>One blamed line. Its text is the sentence a reader hears, so the list needs no template.</summary>
    private sealed class BlameRow
    {
        public BlameRow(BlameLine line) => Line = line;

        public BlameLine Line { get; }

        public override string ToString() => CodeText.DescribeBlameLine(Line);
    }
}
