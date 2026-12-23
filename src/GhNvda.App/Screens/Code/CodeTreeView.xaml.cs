using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using GhNvda.App.Controls;
using GhNvda.Contracts.Abstractions;
using GhNvda.App.Shell;
using GhNvda.Contracts.Localization;
using GhNvda.Contracts.Logging;
using GhNvda.Contracts.Models;
using GhNvda.Contracts.Navigation;
using GhNvda.Services.Code;

namespace GhNvda.App.Screens.Code;

/// <summary>
/// The tree of one repository at one branch: folders first, then files, each alphabetically, which is
/// the order GitHub's own file browser uses. Enter on a folder goes into it, Enter on a file opens it
/// read-only in the detail region, and the path is always on screen and always in its own order.
///
/// The branch is resolved once, on the first load, from the repository's default branch, and every step
/// inside the tree carries it, so walking into a folder costs one request rather than two.
/// </summary>
public partial class CodeTreeView : UserControl, IScreen, IFocusTarget
{
    private readonly CodePathParameter? _parameter;
    private string _branch = string.Empty;
    private bool _loading;
    private bool _refsLoaded;
    private bool _suppressRefChange;
    private string _refNote = string.Empty;
    private bool _refNoteShown;

    /// <summary>Creates the tree screen for one repository, or for no repository when the parameter is null.</summary>
    public CodeTreeView(ScreenContext context, CodePathParameter? parameter)
    {
        Context = context;
        _parameter = parameter;

        InitializeComponent();

        TitleText.Text = Ar.Code.Tree.Title;
        AutomationProperties.SetName(EntryList, Ar.Code.Tree.Title);
        AutomationProperties.SetHelpText(EntryList, Ar.Code.Tree.Hint.Open);
        AutomationProperties.SetName(StatusPane, Ar.A11y.Landmark.Status);

        UpButton.Content = Ar.Code.Tree.Up;
        AutomationProperties.SetName(UpButton, Ar.Code.Tree.Up);

        RefreshButton.Content = Ar.Common.Refresh;
        AutomationProperties.SetName(RefreshButton, Ar.Common.Refresh);

        CommitsButton.Content = Ar.Code.Tree.Commits;
        AutomationProperties.SetName(CommitsButton, Ar.Code.Tree.Commits);

        RefLabelText.Text = Ar.Code.Ref.Label;
        AutomationProperties.SetName(RefCombo, Ar.Code.Ref.Label);
        AutomationProperties.SetHelpText(RefCombo, Ar.Code.Ref.Hint);
        RefCombo.IsEnabled = false;

        UpButton.IsEnabled = false;
        CommitsButton.IsEnabled = false;

        RepositoryLineText.Text = parameter is null ? string.Empty : CodeText.RepositoryLine(parameter.FullName);
        PathLineText.Text = parameter is null ? string.Empty : Strings.Format(Ar.Code.Tree.Path, Ar.Code.Tree.Root);

        UpButton.Click += (_, _) => OpenParent();
        RefreshButton.Click += (_, _) => ReloadAll();
        CommitsButton.Click += (_, _) => OpenCommits();
        RefCombo.SelectionChanged += OnRefChanged;
        EntryList.SelectionChanged += OnSelectionChanged;
        EntryList.KeyDown += OnListKeyDown;
    }

    /// <summary>The services this screen reads.</summary>
    private ScreenContext Context { get; }

    /// <inheritdoc />
    public event EventHandler<AnnouncementRequest>? AnnouncementRequested;

    /// <inheritdoc />
    public string ScreenId => ScreenIds.CodeTree;

    /// <inheritdoc />
    public string AccessibleName => Ar.Code.Tree.Title;

    /// <inheritdoc />
    public UIElement View => this;

    /// <inheritdoc />
    public IReadOnlyDictionary<KeyGesture, string> Shortcuts { get; } = new Dictionary<KeyGesture, string>
    {
        [new KeyGesture(Key.R, ModifierKeys.Control)] = Ar.Common.Refresh,
        [new KeyGesture(Key.Enter)] = Ar.Code.Tree.Hint.Open,
        [new KeyGesture(Key.H, ModifierKeys.Control)] = Ar.Code.Tree.Commits,
    };

    /// <inheritdoc />
    public Task LoadAsync(CancellationToken ct)
    {
        if (_parameter is null)
        {
            ShowWithoutRepository();
            return Task.CompletedTask;
        }

        if (Context.IsDemoSession)
        {
            ShowDemoState();
            return Task.CompletedTask;
        }

        return LoadTreeAsync(ct);
    }

    /// <inheritdoc />
    public bool FocusElement(string elementId)
    {
        if (string.IsNullOrEmpty(elementId) || !elementId.StartsWith("path:", StringComparison.Ordinal))
        {
            return false;
        }

        var path = elementId["path:".Length..];

        for (var index = 0; index < EntryList.Items.Count; index++)
        {
            if (EntryList.Items[index] is not EntryRow row
                || !string.Equals(row.Entry.Path, path, StringComparison.Ordinal))
            {
                continue;
            }

            EntryList.SelectedIndex = index;
            EntryList.ScrollIntoView(EntryList.Items[index]);
            EntryList.UpdateLayout();

            return EntryList.ItemContainerGenerator.ContainerFromIndex(index) is ListBoxItem item
                ? item.Focus()
                : EntryList.Focus();
        }

        return false;
    }

    private async Task LoadTreeAsync(CancellationToken ct)
    {
        if (_parameter is null || _loading)
        {
            return;
        }

        _loading = true;
        UpButton.IsEnabled = false;
        RefreshButton.IsEnabled = false;
        EntryList.Items.Clear();
        ShowStatus(Ar.Code.Tree.Loading);

        try
        {
            var branch = _branch;

            if (branch.Length == 0)
            {
                var repository = await Context.Runner
                    .RunAsync(
                        LogOperations.RepoList,
                        token => Context.Repositories.GetRepositoryAsync(_parameter.Owner, _parameter.Name, token),
                        ct)
                    .ConfigureAwait(true);

                branch = repository?.DefaultBranch ?? string.Empty;
                _branch = branch;
            }

            if (branch.Length == 0)
            {
                ShowStatus(Ar.Code.Tree.NoBranch);
                AnnouncementRequested?.Invoke(this, new AnnouncementRequest(Ar.Code.Tree.NoBranch, AnnouncementPriority.Polite));
                return;
            }

            await EnsureRefsAsync(branch, ct).ConfigureAwait(true);

            var tree = await Context.Runner
                .RunAsync(
                    CodeOperations.Tree,
                    token => Context.Code.GetTreeAsync(_parameter.Owner, _parameter.Name, branch, _parameter.Path, token),
                    ct)
                .ConfigureAwait(true);

            if (tree is null)
            {
                ShowStatus(Ar.Code.Tree.Error.NotFound);
                AnnouncementRequested?.Invoke(this, new AnnouncementRequest(Ar.Code.Tree.Error.NotFound, AnnouncementPriority.Polite));
                return;
            }

            ShowTree(tree);
        }
        catch (GitHubException failure) when (failure.Error.Kind == GitHubErrorKind.NotImplemented)
        {
            ShowStatus(Ar.Error.NotImplemented.Body);
            AnnouncementRequested?.Invoke(this, new AnnouncementRequest(Ar.Error.NotImplemented.Body, AnnouncementPriority.Polite));
        }
        catch (GitHubException failure) when (failure.Error.Kind == GitHubErrorKind.NotFound)
        {
            ShowStatus(Ar.Code.Tree.Error.NotFound);
            AnnouncementRequested?.Invoke(this, new AnnouncementRequest(Ar.Code.Tree.Error.NotFound, AnnouncementPriority.Assertive));
        }
        catch (GitHubException failure)
        {
            var message = ErrorText.Body(failure.Error);
            ShowStatus(message);
            AnnouncementRequested?.Invoke(this, new AnnouncementRequest(message, AnnouncementPriority.Assertive));
            ErrorDialog.Show(Window.GetWindow(this), failure.Error);
        }
        catch (OperationCanceledException)
        {
            ShowStatus(Ar.Device.Cancelled);
        }
        finally
        {
            _loading = false;
            RefreshButton.IsEnabled = true;
            UpButton.IsEnabled = !string.IsNullOrEmpty(_parameter?.Path);
            CommitsButton.IsEnabled = _branch.Length > 0;
            AppendRefNote();
        }
    }

    private void ShowTree(RepositoryTree tree)
    {
        PathLineText.Text = CodeText.PathLine(tree);

        foreach (var entry in tree.Entries)
        {
            EntryList.Items.Add(new EntryRow(entry));
        }

        if (tree.Entries.Count == 0)
        {
            ShowStatus(Ar.Empty.Code.Title + Environment.NewLine + Ar.Empty.Code.Body);
            AnnouncementRequested?.Invoke(this, new AnnouncementRequest(Ar.Empty.Code.Title, AnnouncementPriority.Polite));
            return;
        }

        ShowStatus(Strings.Format(Ar.Code.Tree.Loaded, tree.Entries.Count));
        AnnouncementRequested?.Invoke(
            this,
            new AnnouncementRequest(Strings.Format(Ar.A11y.Announce.Loaded, tree.Entries.Count), AnnouncementPriority.Polite));

        // Walking into a folder replaces this screen with the folder's own screen, so focus has to move
        // into the new list. Coming in from the sidebar leaves focus in the sidebar, as every list does.
        if (!tree.IsRoot)
        {
            FocusFirstEntry();
        }
    }

    private void FocusFirstEntry()
    {
        EntryList.UpdateLayout();

        if (EntryList.Items.Count > 0 && EntryList.ItemContainerGenerator.ContainerFromIndex(0) is ListBoxItem first)
        {
            first.Focus();
            return;
        }

        EntryList.Focus();
    }

    private void OpenParent()
    {
        if (_parameter is null || _parameter.Path.Length == 0)
        {
            return;
        }

        var cut = _parameter.Path.LastIndexOf('/');
        var parent = cut <= 0 ? string.Empty : _parameter.Path[..cut];

        Navigate(new CodePathParameter(_parameter.Owner, _parameter.Name, parent, _branch));
    }

    private void Navigate(CodePathParameter parameter)
    {
        var entry = new NavigationEntry(ScreenIds.CodeTree, ShellRegionId.List, Ar.Code.Tree.Title, parameter);
        _ = Context.Navigate(entry);
    }

    private void OnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (EntryList.SelectedItem is not EntryRow row)
        {
            return;
        }

        ShowStatus(row.ToString());
        Context.RecordFocus(CodeText.FocusId(row.Entry.Path));
    }

    private void OnListKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || EntryList.SelectedItem is not EntryRow row || _parameter is null)
        {
            return;
        }

        e.Handled = true;

        switch (row.Entry.Kind)
        {
            case TreeEntryKind.Directory:
                Navigate(new CodePathParameter(_parameter.Owner, _parameter.Name, row.Entry.Path, _branch));
                break;

            case TreeEntryKind.File:
                var file = new CodeFileParameter(_parameter.Owner, _parameter.Name, row.Entry.Path, _branch);
                var entry = new NavigationEntry(ScreenIds.CodeFile, ShellRegionId.Detail, Ar.Code.File.Title, file);
                _ = Context.Navigate(entry);
                break;

            default:
                // A submodule is another repository, and this app opens one repository at a time.
                ShowStatus(Ar.Code.Tree.Submodule.NoOpen);
                AnnouncementRequested?.Invoke(this, new AnnouncementRequest(Ar.Code.Tree.Submodule.NoOpen, AnnouncementPriority.Polite));
                break;
        }
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        var modifiers = Keyboard.Modifiers;

        if (e.Key == Key.R && (modifiers & ModifierKeys.Control) == ModifierKeys.Control)
        {
            e.Handled = true;
            ReloadAll();
            return;
        }

        if (e.Key == Key.H && (modifiers & ModifierKeys.Control) == ModifierKeys.Control)
        {
            e.Handled = true;
            OpenCommits();
        }
    }

    /// <summary>
    /// Reloads the folder and the branches and tags together, which is what a refresh means here: a branch
    /// pushed since the screen opened has to appear in the switch, or the switch is a stale list.
    /// </summary>
    private void ReloadAll()
    {
        _refsLoaded = false;
        _refNoteShown = false;
        _refNote = string.Empty;

        _suppressRefChange = true;
        RefCombo.Items.Clear();
        RefCombo.SelectedIndex = -1;
        _suppressRefChange = false;
        RefCombo.IsEnabled = false;

        _ = LoadTreeAsync(CancellationToken.None);
    }

    /// <summary>
    /// Reads the branches and tags once, and fills the switch with them. A failure here is reported in the
    /// status line and never blocks the tree: the folder is still readable at the branch it was opened on,
    /// and losing the switch is not worth losing the screen.
    /// </summary>
    private async Task EnsureRefsAsync(string branch, CancellationToken ct)
    {
        if (_refsLoaded || _parameter is null)
        {
            return;
        }

        _refsLoaded = true;

        try
        {
            var refs = await Context.Runner
                .RunAsync(
                    CodeOperations.Refs,
                    token => Context.Code.GetRefsAsync(_parameter.Owner, _parameter.Name, token),
                    ct)
                .ConfigureAwait(true);

            if (refs is null || refs.IsEmpty)
            {
                _refNote = refs is null ? Ar.Code.Ref.Failed : Ar.Code.Ref.None;
                RefCombo.IsEnabled = false;
                return;
            }

            _suppressRefChange = true;

            foreach (var reference in refs.Refs)
            {
                RefCombo.Items.Add(new RefChoice(reference));
            }

            SelectRef(branch);
            _suppressRefChange = false;
            RefCombo.IsEnabled = true;

            _refNote = refs.Truncated
                ? CodeText.RefCountLine(refs) + " " + CodeText.RefTruncatedLine
                : CodeText.RefCountLine(refs);
        }
        catch (OperationCanceledException)
        {
            RefCombo.IsEnabled = false;
        }
        catch (GitHubException)
        {
            _refNote = Ar.Code.Ref.Failed;
            RefCombo.IsEnabled = false;
        }
        finally
        {
            _suppressRefChange = false;
        }
    }

    /// <summary>Puts the switch on the branch the tree is showing, without that counting as a change.</summary>
    private void SelectRef(string branch)
    {
        for (var index = 0; index < RefCombo.Items.Count; index++)
        {
            if (RefCombo.Items[index] is RefChoice choice
                && choice.Reference.Kind == CodeRefKind.Branch
                && string.Equals(choice.Reference.Name, branch, StringComparison.Ordinal))
            {
                RefCombo.SelectedIndex = index;
                return;
            }
        }

        for (var index = 0; index < RefCombo.Items.Count; index++)
        {
            if (RefCombo.Items[index] is RefChoice choice
                && string.Equals(choice.Reference.Name, branch, StringComparison.Ordinal))
            {
                RefCombo.SelectedIndex = index;
                return;
            }
        }
    }

    /// <summary>
    /// Switching the branch or the tag reopens the same path at the ref that was chosen. The path is kept
    /// on purpose: it is where the reader was, and a path that is gone at the new ref says so in Arabic and
    /// leaves the up button as the way out.
    /// </summary>
    private void OnRefChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressRefChange || _parameter is null || RefCombo.SelectedItem is not RefChoice choice)
        {
            return;
        }

        if (string.Equals(choice.Reference.Name, _branch, StringComparison.Ordinal))
        {
            return;
        }

        var parameter = new CodePathParameter(_parameter.Owner, _parameter.Name, _parameter.Path, choice.Reference.Name);
        Navigate(parameter);
    }

    /// <summary>
    /// Opens the commits of the branch the tree is on, in the detail region, so the tree stays where the
    /// reader left it and the list they are reading is not replaced by another list.
    /// </summary>
    private void OpenCommits()
    {
        if (_parameter is null || _branch.Length == 0)
        {
            return;
        }

        var parameter = new CommitListParameter(_parameter.Owner, _parameter.Name, _branch, null);
        var entry = new NavigationEntry(ScreenIds.CodeCommits, ShellRegionId.Detail, Ar.Code.Commits.Title, parameter);
        _ = Context.Navigate(entry);
    }

    /// <summary>
    /// Adds the one line about the switch to whatever the screen already says, once, so the count of
    /// branches and tags is spoken without replacing the sentence about the folder.
    /// </summary>
    private void AppendRefNote()
    {
        if (_refNoteShown || _refNote.Length == 0)
        {
            return;
        }

        _refNoteShown = true;

        var current = StatusPane.Text;

        StatusPane.SetReadableText(current.Length == 0 ? _refNote : current + Environment.NewLine + _refNote);
    }

    private void ShowWithoutRepository()
    {
        UpButton.IsEnabled = false;
        RefreshButton.IsEnabled = false;
        ShowStatus(Ar.Code.Tree.NoRepository);
        AnnouncementRequested?.Invoke(this, new AnnouncementRequest(Ar.Code.Tree.NoRepository, AnnouncementPriority.Polite));
    }

    private void ShowDemoState()
    {
        UpButton.IsEnabled = false;
        RefreshButton.IsEnabled = false;
        ShowStatus(Ar.App.Demo.SignedOut);
        AnnouncementRequested?.Invoke(this, new AnnouncementRequest(Ar.App.Demo.SignedOut, AnnouncementPriority.Polite));
    }

    private void ShowStatus(string text) => StatusPane.SetReadableText(text);

    /// <summary>One ref in the switch. Its text is the sentence a reader hears for it.</summary>
    private sealed class RefChoice
    {
        public RefChoice(CodeRef reference) => Reference = reference;

        public CodeRef Reference { get; }

        public override string ToString() => CodeText.DescribeRef(Reference);
    }

    /// <summary>One row. Its text is the sentence a reader hears, so the list needs no template.</summary>
    private sealed class EntryRow
    {
        public EntryRow(TreeEntry entry) => Entry = entry;

        public TreeEntry Entry { get; }

        public override string ToString() => CodeText.DescribeEntry(Entry);
    }
}
