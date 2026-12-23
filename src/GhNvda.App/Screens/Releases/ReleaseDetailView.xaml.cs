using System.Diagnostics;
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
using GhNvda.Contracts.Logging;
using GhNvda.Contracts.Models;
using GhNvda.Contracts.Navigation;
using GhNvda.Services.Releases;

namespace GhNvda.App.Screens.Releases;

/// <summary>
/// One release: its facts, its notes and its files, and the download that brings a file to this machine.
///
/// The download is the reason this screen exists, so it is built for a reader who cannot see a bar move:
/// the pane speaks at 25, 50, 75 and 100 per cent and at nothing else, the sentence under it carries the
/// bytes so far and the percentage, cancelling is one button away while it runs, a finished download says
/// the file name and the full path it was saved to, and a failed one says what failed and what to do
/// while the technical detail stays in the log.
/// </summary>
public partial class ReleaseDetailView : UserControl, IScreen, IFocusTarget
{
    private readonly ScreenContext _context;
    private readonly ReleaseDetailParameter _release;
    private ReleaseAsset? _selectedAsset;
    private string? _savedPath;
    private CancellationTokenSource? _cancellation;
    private bool _downloading;
    private bool _uploading;
    private ReleaseInfo? _detail;

    /// <summary>Creates the screen for one release of one repository.</summary>
    public ReleaseDetailView(ScreenContext context, ReleaseDetailParameter release)
    {
        _context = context;
        _release = release;

        InitializeComponent();

        HeadingText.Text = Strings.Format(Ar.Release.Detail.Title, Bidi.Isolate(release.TagName));
        NotesHeading.Text = Ar.Release.List.Notes.Title;
        AssetsHeading.Text = Ar.Release.List.Assets;
        HintText.Text = Ar.Release.Detail.Hint.Download;

        AutomationProperties.SetName(MetadataPane, Ar.Release.Detail.Metadata);
        AutomationProperties.SetName(NotesPane, Ar.Release.List.Notes.Title);
        AutomationProperties.SetName(AssetList, Ar.Release.Detail.AssetList);
        AutomationProperties.SetHelpText(AssetList, Ar.Release.Detail.Hint.Download);
        AutomationProperties.SetName(DownloadStatusPane, Ar.A11y.Landmark.Status);

        DownloadButton.Content = Ar.A11y.Button.Download;
        AutomationProperties.SetName(DownloadButton, Ar.A11y.Button.Download);
        DownloadButton.IsEnabled = false;

        CancelButton.Content = Ar.Progress.Download.Cancel;
        AutomationProperties.SetName(CancelButton, Ar.Progress.Download.Cancel);

        OpenFolderButton.Content = Ar.Progress.Download.OpenFolder;
        AutomationProperties.SetName(OpenFolderButton, Ar.Progress.Download.OpenFolder);

        // The three actions on the release itself. They stay disabled until the release has loaded and
        // until an account exists: a demo session has no token, so every one of them would fail.
        EditButton.Content = Ar.Release.Write.EditButton;
        AutomationProperties.SetName(EditButton, Ar.Release.Write.EditButton);
        EditButton.IsEnabled = false;

        DeleteButton.Content = Ar.Release.Write.Delete;
        AutomationProperties.SetName(DeleteButton, Ar.Release.Write.Delete);
        DeleteButton.IsEnabled = false;

        UploadButton.Content = Ar.Release.Write.UploadButton;
        AutomationProperties.SetName(UploadButton, Ar.Release.Write.UploadButton);
        AutomationProperties.SetHelpText(UploadButton, Ar.Release.Write.UploadHint);
        UploadButton.IsEnabled = false;

        // The bar's own milestones are spoken through the screen, so the shell announces them the same
        // way it announces everything else this screen says.
        Progress.AnnouncementRequested += (_, request) => AnnouncementRequested?.Invoke(this, request);

        AssetList.SelectionChanged += OnAssetSelected;
        AssetList.KeyDown += OnAssetKeyDown;
        DownloadButton.Click += (_, _) => _ = DownloadAsync();
        CancelButton.Click += (_, _) => CancelDownload();
        OpenFolderButton.Click += (_, _) => OpenFolder();
        EditButton.Click += (_, _) => OpenEditForm();
        DeleteButton.Click += (_, _) => _ = DeleteReleaseAsync();
        UploadButton.Click += (_, _) => _ = UploadAssetAsync();
    }

    /// <inheritdoc />
    public event EventHandler<AnnouncementRequest>? AnnouncementRequested;

    /// <inheritdoc />
    public string ScreenId => ScreenIds.ReleaseDetail;

    /// <inheritdoc />
    public string AccessibleName => Ar.Release.Detail.ScreenName;

    /// <inheritdoc />
    public UIElement View => this;

    /// <inheritdoc />
    public IReadOnlyDictionary<KeyGesture, string> Shortcuts { get; } = new Dictionary<KeyGesture, string>
    {
        [new KeyGesture(Key.R, ModifierKeys.Control)] = Ar.Common.Refresh,
        [new KeyGesture(Key.Enter)] = Ar.Release.Detail.Hint.Download,
    };

    /// <inheritdoc />
    public Task LoadAsync(CancellationToken ct) => ReloadAsync(ct);

    /// <inheritdoc />
    public bool FocusElement(string elementId)
    {
        switch (elementId)
        {
            case "meta":
                return MetadataPane.Focus();

            case "notes":
                return NotesPane.Focus();
        }

        if (string.IsNullOrEmpty(elementId) || !elementId.StartsWith("asset:", StringComparison.Ordinal))
        {
            return false;
        }

        if (!int.TryParse(elementId["asset:".Length..], out var index))
        {
            return false;
        }

        if (index < 0 || index >= AssetList.Items.Count)
        {
            return false;
        }

        AssetList.SelectedIndex = index;
        AssetList.ScrollIntoView(AssetList.Items[index]);
        AssetList.UpdateLayout();

        if (AssetList.ItemContainerGenerator.ContainerFromIndex(index) is ListBoxItem item)
        {
            return item.Focus();
        }

        return AssetList.Focus();
    }

    private async Task ReloadAsync(CancellationToken ct)
    {
        if (_downloading || _uploading)
        {
            return;
        }

        MetadataPane.SetReadableText(Ar.Release.Detail.Loading);
        NotesPane.SetReadableText(string.Empty);
        AssetList.Items.Clear();
        DownloadButton.IsEnabled = false;

        try
        {
            var detail = await _context.Runner
                .RunAsync(
                    ReleaseOperations.Detail,
                    token => _context.Releases.GetReleaseAsync(_release.Owner, _release.Name, _release.TagName, token),
                    ct)
                .ConfigureAwait(true);

            if (detail is null)
            {
                ShowNotFound();
                return;
            }

            Fill(detail);
        }
        catch (GitHubException failure) when (failure.Error.Kind == GitHubErrorKind.NotFound)
        {
            ShowNotFound();
        }
        catch (GitHubException failure)
        {
            var message = ErrorText.Body(failure.Error);
            MetadataPane.SetReadableText(message);
            Announce(message, assertive: true);
            ErrorDialog.Show(Window.GetWindow(this), failure.Error);
        }
        catch (OperationCanceledException)
        {
            MetadataPane.SetReadableText(Ar.Device.Cancelled);
        }
    }

    private void Fill(ReleaseInfo detail)
    {
        _detail = detail;
        SetReleaseActionsEnabled(true);

        HeadingText.Text = Strings.Format(Ar.Release.Detail.Title, Bidi.Isolate(detail.DisplayName));
        MetadataPane.SetReadableText(string.Join(Environment.NewLine, ReleaseText.DetailLines(detail)));
        NotesPane.SetReadableText(
            string.IsNullOrWhiteSpace(detail.Description) ? Ar.Release.List.Notes.Empty : detail.Description!);

        AssetList.Items.Clear();

        foreach (var asset in detail.Assets)
        {
            AssetList.Items.Add(new AssetRow(ReleaseText.DescribeAsset(asset), asset));
        }

        if (detail.Assets.Count == 0)
        {
            AssetList.Visibility = Visibility.Collapsed;
            ShowDownloadStatus(Ar.Release.List.Asset.Missing);
        }
        else
        {
            AssetList.Visibility = Visibility.Visible;
            AssetList.SelectedIndex = 0;
        }

        var announcement = detail.Assets.Count == 0
            ? Strings.Format(Ar.Release.Detail.Loaded, Bidi.Isolate(detail.DisplayName))
            : Strings.Format(
                Ar.Release.Detail.LoadedWithAssets,
                Bidi.Isolate(detail.DisplayName),
                NumberText.Format(detail.AssetTotalCount));

        Announce(announcement, assertive: false);
    }

    private void ShowNotFound()
    {
        _detail = null;
        SetReleaseActionsEnabled(false);
        _selectedAsset = null;
        AssetList.Items.Clear();
        AssetList.Visibility = Visibility.Collapsed;
        NotesPane.SetReadableText(string.Empty);
        DownloadButton.IsEnabled = false;
        MetadataPane.SetReadableText(Ar.Release.Detail.NotFound);
        Announce(Ar.Release.Detail.NotFound, assertive: true);
    }

    private void OnAssetSelected(object sender, SelectionChangedEventArgs e)
    {
        _selectedAsset = (AssetList.SelectedItem as AssetRow)?.Asset;
        DownloadButton.IsEnabled = _selectedAsset is not null && !_downloading;

        if (AssetList.SelectedItem is AssetRow row)
        {
            _context.RecordFocus(ReleaseText.AssetFocusId(AssetList.SelectedIndex));
            ShowDownloadStatus(row.ToString());
        }
    }

    private void OnAssetKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || AssetList.SelectedItem is not AssetRow)
        {
            return;
        }

        e.Handled = true;
        _ = DownloadAsync();
    }

    private async Task DownloadAsync()
    {
        if (_downloading || _selectedAsset is not { } asset)
        {
            return;
        }

        var assetName = asset.Name;
        var started = ReleaseText.DownloadStarted(assetName);
        var total = asset.SizeInBytes;

        _downloading = true;
        _savedPath = null;
        _cancellation = new CancellationTokenSource();

        DownloadButton.IsEnabled = false;
        CancelButton.Visibility = Visibility.Visible;
        CancelButton.IsEnabled = true;
        OpenFolderButton.Visibility = Visibility.Collapsed;

        Progress.Begin(started);
        ShowDownloadStatus(started);
        Announce(started, assertive: false);

        // The callback runs on the thread that created it, which is this one, so every write below is a
        // window update on the UI thread.
        //
        // The bar is moved once every five per cent rather than once per chunk: the bar's own text is a
        // live region, and a value that changes a hundred times a second is a screen reader that cannot
        // finish a sentence. The line under it carries the exact byte count, which is not a live region
        // and is therefore free to be precise.
        var lastPercent = -1;
        var progress = new Progress<long>(bytes =>
        {
            var percent = total > 0 ? (int)Math.Clamp(bytes * 100 / total, 0, 100) : 0;

            if (percent != lastPercent && (percent % 5 == 0 || percent == 100))
            {
                lastPercent = percent;
                Progress.Report(percent, started);
            }

            ShowDownloadStatus(ReleaseText.DownloadProgress(bytes, total, percent));
        });

        try
        {
            var request = new AssetDownloadRequest(_release.Owner, _release.Name, _release.TagName, asset);

            var result = await _context.Runner
                .RunAsync(
                    ReleaseOperations.Download,
                    token => _context.Downloads.DownloadAsync(request, progress, token),
                    _cancellation.Token)
                .ConfigureAwait(true);

            _savedPath = result.FilePath;

            // One sentence for a reader: what arrived, and where it went. The two lines below it are for
            // a person reading the screen, which is why the path is repeated there.
            Progress.Complete(Strings.Format(
                Ar.A11y.Announce.DownloadSaved,
                Bidi.Isolate(assetName),
                result.FilePath));

            ShowDownloadStatus(ReleaseText.DownloadFinished(assetName, result.FilePath));

            OpenFolderButton.Visibility = Visibility.Visible;
            OpenFolderButton.IsEnabled = true;
        }
        catch (OperationCanceledException)
        {
            var cancelled = ReleaseText.DownloadCancelled();
            Progress.Reset();
            ShowDownloadStatus(cancelled);
            Announce(cancelled, assertive: false);
        }
        catch (GitHubException failure)
        {
            // The sentence names the file; the dialog says what went wrong and what to do about it, and
            // the technical detail stays in the log, where a developer reads it.
            var failed = ReleaseText.DownloadFailed(assetName);
            var message = ErrorText.Body(failure.Error);

            Progress.Reset();
            ShowDownloadStatus(failed + Environment.NewLine + message);
            Announce(message, assertive: true);
            ErrorDialog.Show(Window.GetWindow(this), failure.Error);
        }
        finally
        {
            _downloading = false;
            _cancellation?.Dispose();
            _cancellation = null;

            CancelButton.Visibility = Visibility.Collapsed;
            DownloadButton.IsEnabled = _selectedAsset is not null;
        }
    }

    private void CancelDownload()
    {
        if (_cancellation is null)
        {
            return;
        }

        CancelButton.IsEnabled = false;
        _cancellation.Cancel();
    }

    private void OpenFolder()
    {
        if (_savedPath is null)
        {
            return;
        }

        try
        {
            // Explorer selects the file, so the reader lands on the thing they just downloaded rather
            // than on a folder they have to search.
            Process.Start(new ProcessStartInfo("explorer.exe", "/select,\"" + _savedPath + "\"")
            {
                UseShellExecute = true,
            });
        }
        catch (Exception exception)
        {
            // Opening a folder can fail on a machine whose shell is restricted. It is recorded, and the
            // reader is told the path is still on the screen above.
            _context.Logger.Error(LogOperations.ReleaseDownload, exception);
            var message = Ar.Release.Download.OpenFolderFailed;
            ShowDownloadStatus(message);
            Announce(message, assertive: true);
        }
    }

    /// <summary>Opens the form over this release's own values, so an edit starts from what exists.</summary>
    private void OpenEditForm()
    {
        if (_detail is not { } detail)
        {
            return;
        }

        var entry = new NavigationEntry(
            ScreenIds.ReleaseCompose,
            ShellRegionId.Detail,
            Ar.Release.Write.Edit.Title,
            new ReleaseComposeParameter(
                _release.Owner,
                _release.Name,
                detail.Id,
                detail.TagName,
                detail.Name,
                detail.Description,
                detail.IsDraft,
                detail.IsPrerelease));

        _ = _context.Navigate(entry);
    }

    /// <summary>
    /// Deletes this release after one question, then goes back to the repository's releases: the screen
    /// that is left describes a release that no longer exists, and a reader who stayed on it would hear the
    /// facts of something deleted.
    /// </summary>
    private async Task DeleteReleaseAsync()
    {
        if (_detail is not { } detail || _downloading || _uploading)
        {
            return;
        }

        var confirmed = ConfirmDialog.Ask(
            Window.GetWindow(this),
            Ar.Release.Write.DeleteTitle,
            ReleaseWriteText.ConfirmDelete(detail, _release.FullName),
            Ar.Release.Write.Delete);

        if (!confirmed)
        {
            DeleteButton.Focus();
            return;
        }

        SetReleaseActionsEnabled(false);
        DownloadButton.IsEnabled = false;
        ShowDownloadStatus(Ar.Release.Write.Sending);

        try
        {
            await _context.Runner
                .RunAsync(
                    ReleaseOperations.Delete,
                    async token =>
                    {
                        await _context.ReleaseWrites.DeleteAsync(_release.Owner, _release.Name, detail.Id, token).ConfigureAwait(false);
                        return true;
                    },
                    CancellationToken.None)
                .ConfigureAwait(true);

            var sentence = ReleaseWriteText.Deleted(detail.DisplayName, detail.TagName);
            Announce(sentence, assertive: true);

            await _context.Navigate(new NavigationEntry(
                ScreenIds.ReleasesList,
                ShellRegionId.List,
                Ar.Release.List.Title,
                new ReleaseListParameter(_release.Owner, _release.Name))).ConfigureAwait(true);
        }
        catch (GitHubException failure)
        {
            var message = ErrorText.Body(failure.Error);
            ShowDownloadStatus(Ar.Release.Write.DeleteFailed + Environment.NewLine + message);
            Announce(message, assertive: true);
            ErrorDialog.Show(Window.GetWindow(this), failure.Error);
            SetReleaseActionsEnabled(true);
        }
        catch (OperationCanceledException)
        {
            ShowDownloadStatus(Ar.Device.Cancelled);
            SetReleaseActionsEnabled(true);
        }
    }

    /// <summary>
    /// Sends one file from this machine to this release. The file is chosen with the system picker, its
    /// name and size are said back before anything is sent, and the upload reports bytes the same way a
    /// download does: four milestones through the pane, the exact figure on the line under it.
    /// </summary>
    private async Task UploadAssetAsync()
    {
        if (_detail is not { } detail || _downloading || _uploading)
        {
            return;
        }

        var picker = new Microsoft.Win32.OpenFileDialog
        {
            Title = Ar.Release.Write.UploadButton,
            CheckFileExists = true,
            Multiselect = false,
        };

        var chosen = picker.ShowDialog(Window.GetWindow(this));

        if (chosen != true || string.IsNullOrWhiteSpace(picker.FileName))
        {
            ShowDownloadStatus(Ar.Release.Write.UploadNoFile);
            Announce(Ar.Release.Write.UploadNoFile, assertive: false);
            return;
        }

        var path = picker.FileName;
        var fileName = System.IO.Path.GetFileName(path);
        var size = new System.IO.FileInfo(path).Length;

        var confirmed = ConfirmDialog.Ask(
            Window.GetWindow(this),
            Ar.Release.Write.UploadTitle,
            ReleaseWriteText.ConfirmUpload(fileName, size, detail.DisplayName),
            Ar.Release.Write.UploadButton);

        if (!confirmed)
        {
            UploadButton.Focus();
            return;
        }

        var started = ReleaseWriteText.UploadStarted(fileName);

        _uploading = true;
        _cancellation = new CancellationTokenSource();
        SetReleaseActionsEnabled(false);
        DownloadButton.IsEnabled = false;
        CancelButton.Content = Ar.Progress.Download.Cancel;
        AutomationProperties.SetName(CancelButton, Ar.Progress.Download.Cancel);
        CancelButton.Visibility = Visibility.Visible;
        CancelButton.IsEnabled = true;

        Progress.Begin(started);
        ShowDownloadStatus(started);
        Announce(started, assertive: false);

        var lastPercent = -1;
        var progress = new Progress<long>(sent =>
        {
            var percent = size > 0 ? (int)Math.Clamp(sent * 100 / size, 0, 100) : 0;

            if (percent != lastPercent && (percent % 5 == 0 || percent == 100))
            {
                lastPercent = percent;
                Progress.Report(percent, started);
            }

            ShowDownloadStatus(ReleaseWriteText.UploadProgress(sent, size, percent));
        });

        try
        {
            var request = new AssetUploadRequest(_release.Owner, _release.Name, detail.Id, path);

            await _context.Runner
                .RunAsync(
                    ReleaseOperations.UploadAsset,
                    async token =>
                    {
                        await _context.Uploads.UploadAsync(request, progress, token).ConfigureAwait(false);
                        return true;
                    },
                    _cancellation.Token)
                .ConfigureAwait(true);

            var finished = ReleaseWriteText.UploadFinished(fileName);
            Progress.Complete(finished);
            ShowDownloadStatus(finished);
            Announce(finished, assertive: true);

            // The asset list is re-read, so the file that arrived is a row like the ones already there.
            await ReloadAsync(CancellationToken.None).ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            var cancelled = Ar.Release.Write.UploadCancelled;
            Progress.Reset();
            ShowDownloadStatus(cancelled);
            Announce(cancelled, assertive: false);
        }
        catch (GitHubException failure)
        {
            var failed = ReleaseWriteText.UploadFailed(fileName);
            var message = ErrorText.Body(failure.Error);

            Progress.Reset();
            ShowDownloadStatus(failed + Environment.NewLine + message);
            Announce(message, assertive: true);
            ErrorDialog.Show(Window.GetWindow(this), failure.Error);
        }
        finally
        {
            _uploading = false;
            _cancellation?.Dispose();
            _cancellation = null;
            CancelButton.Visibility = Visibility.Collapsed;
            SetReleaseActionsEnabled(_detail is not null);
            DownloadButton.IsEnabled = _selectedAsset is not null;
        }
    }

    /// <summary>
    /// Enables or disables the three actions together. A demo session has no token, so they stay off and
    /// the screen never offers a button that can only fail.
    /// </summary>
    private void SetReleaseActionsEnabled(bool enabled)
    {
        var allowed = enabled && !_context.IsDemoSession;

        EditButton.IsEnabled = allowed;
        DeleteButton.IsEnabled = allowed;
        UploadButton.IsEnabled = allowed;
    }

    private void ShowDownloadStatus(string text) => DownloadStatusPane.SetReadableText(text);

    private void Announce(string text, bool assertive) =>
        AnnouncementRequested?.Invoke(
            this,
            new AnnouncementRequest(text, assertive ? AnnouncementPriority.Assertive : AnnouncementPriority.Polite));

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.R && (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
        {
            e.Handled = true;
            _ = ReloadAsync(CancellationToken.None);
        }
    }

    /// <summary>One file row: its sentence as the accessible name, and the asset it stands for.</summary>
    private sealed class AssetRow
    {
        private readonly string _text;

        public AssetRow(string text, ReleaseAsset asset)
        {
            _text = text;
            Asset = asset;
        }

        public ReleaseAsset Asset { get; }

        public override string ToString() => _text;
    }
}
