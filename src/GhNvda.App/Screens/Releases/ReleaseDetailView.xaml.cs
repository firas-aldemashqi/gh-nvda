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

        // The bar's own milestones are spoken through the screen, so the shell announces them the same
        // way it announces everything else this screen says.
        Progress.AnnouncementRequested += (_, request) => AnnouncementRequested?.Invoke(this, request);

        AssetList.SelectionChanged += OnAssetSelected;
        AssetList.KeyDown += OnAssetKeyDown;
        DownloadButton.Click += (_, _) => _ = DownloadAsync();
        CancelButton.Click += (_, _) => CancelDownload();
        OpenFolderButton.Click += (_, _) => OpenFolder();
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
        if (_downloading)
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
        if (!_downloading || _cancellation is null)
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
