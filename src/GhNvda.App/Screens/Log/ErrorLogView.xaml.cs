using GhNvda.App.Shell;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using GhNvda.App.Composition;
using GhNvda.App.Controls;
using GhNvda.Contracts.Abstractions;
using GhNvda.Contracts.Formatting;
using GhNvda.Contracts.Localization;
using GhNvda.Contracts.Logging;
using GhNvda.Contracts.Navigation;

namespace GhNvda.App.Screens.Log;

/// <summary>
/// The in-app log reader. Every operation writes an entry, every failure writes one with its time, what
/// was attempted and the details, and this screen is where the user reads them without leaving the app.
/// It reads the same files the writer writes, newest first.
/// </summary>
public partial class ErrorLogView : UserControl, IScreen
{
    private const int MaxEntries = 300;

    private readonly IOperationRunner _runner;
    private readonly IErrorLogReader _logReader;
    private readonly IAppLogger _logger;
    private readonly List<LogEntry> _entries = new();

    /// <summary>Creates the screen over the composed services.</summary>
    public ErrorLogView(IOperationRunner runner, IErrorLogReader logReader, IAppLogger logger)
    {
        _runner = runner;
        _logReader = logReader;
        _logger = logger;

        InitializeComponent();

        Localize();
        Wire();
    }

    /// <inheritdoc />
    public event EventHandler<AnnouncementRequest>? AnnouncementRequested;

    /// <inheritdoc />
    public string ScreenId => "log.list";

    /// <inheritdoc />
    public string AccessibleName => Ar.Log.Title;

    /// <inheritdoc />
    public UIElement View => this;

    /// <inheritdoc />
    public IReadOnlyDictionary<KeyGesture, string> Shortcuts { get; } = new Dictionary<KeyGesture, string>();

    /// <inheritdoc />
    public Task LoadAsync(CancellationToken ct) => ReloadAsync(ct);

    private void Localize()
    {
        TitleText.Text = Ar.Log.Title;

        RefreshButton.Content = Ar.Common.Refresh;
        AutomationProperties.SetName(RefreshButton, Ar.Log.Refresh);

        CopyButton.Content = Ar.Common.Copy;
        AutomationProperties.SetName(CopyButton, Ar.Log.CopyDetails);

        ClearButton.Content = Ar.Log.ClearAll;
        AutomationProperties.SetName(ClearButton, Ar.Log.ClearAll);

        AutomationProperties.SetName(EntryList, Ar.Log.List.Label);
        AutomationProperties.SetName(DetailPane, Ar.Log.Detail.Label);

        ShowDetail(Ar.Log.Detail.Empty);
    }

    private void Wire()
    {
        RefreshButton.Click += (_, _) => _ = ReloadAsync(CancellationToken.None);
        CopyButton.Click += (_, _) => CopyDetails();
        ClearButton.Click += (_, _) => _ = ClearAsync();
        EntryList.SelectionChanged += OnSelectionChanged;
    }

    private async Task ReloadAsync(CancellationToken ct)
    {
        try
        {
            var entries = await _runner
                .RunAsync(LogOperations.LogRead, token => _logReader.ReadAsync(new LogQuery(MaxEntries: MaxEntries), token), ct)
                .ConfigureAwait(true);

            _entries.Clear();
            _entries.AddRange(entries);

            EntryList.Items.Clear();
            foreach (var entry in _entries)
            {
                EntryList.Items.Add(Describe(entry));
            }

            if (_entries.Count == 0)
            {
                ShowDetail(Ar.Log.List.Empty);
            }

            AnnouncementRequested?.Invoke(
                this,
                new AnnouncementRequest(Strings.Format(Ar.Log.Loaded, _entries.Count), AnnouncementPriority.Polite));
        }
        catch (Exception exception)
        {
            _logger.Error(LogOperations.LogRead, exception);
            ShowDetail(Ar.Log.List.Empty);
        }
    }

    private static string MessageOf(LogEntry entry)
    {
        if (string.IsNullOrEmpty(entry.MessageKey))
        {
            return entry.Detail ?? string.Empty;
        }

        var arguments = new object?[entry.MessageArguments.Count];
        for (var index = 0; index < arguments.Length; index++)
        {
            arguments[index] = entry.MessageArguments[index];
        }

        try
        {
            return Strings.FormatKey(entry.MessageKey, arguments);
        }
        catch (FormatException)
        {
            return entry.MessageKey;
        }
    }

    private static string LevelName(LogLevel level)
    {
        if (level == LogLevel.Error)
        {
            return Ar.Log.Level.Error;
        }

        if (level == LogLevel.Warning)
        {
            return Ar.Log.Level.Warning;
        }

        return Ar.Log.Level.Info;
    }

    private static string Describe(LogEntry entry)
    {
        var operation = LogOperationNames.NameOf(entry.Operation) ?? entry.Operation;

        return Strings.Format(
            Ar.Log.Entry,
            DateText.Format(entry.TimestampUtc),
            LevelName(entry.Level),
            operation,
            MessageOf(entry));
    }

    private async Task ClearAsync()
    {
        var confirmed = ConfirmDialog.Ask(
            Window.GetWindow(this),
            Ar.Log.Confirm.Title,
            Ar.Log.Confirm.Body,
            Ar.Log.Confirm.Yes);

        if (!confirmed)
        {
            return;
        }

        try
        {
            await _runner
                .RunAsync(LogOperations.LogClear, token => _logReader.ClearAsync(token), CancellationToken.None)
                .ConfigureAwait(true);

            _entries.Clear();
            EntryList.Items.Clear();
            ShowDetail(Ar.Log.List.Empty);
            AnnouncementRequested?.Invoke(
                this,
                new AnnouncementRequest(Ar.Log.Cleared, AnnouncementPriority.Polite));
        }
        catch (Exception exception)
        {
            _logger.Error(LogOperations.LogClear, exception);
        }
    }

    private void CopyDetails()
    {
        var text = DetailPane.Text;

        if (string.IsNullOrWhiteSpace(text))
        {
            return;
        }

        try
        {
            Clipboard.SetText(text);
            AnnouncementRequested?.Invoke(
                this,
                new AnnouncementRequest(Ar.A11y.Announce.Copied, AnnouncementPriority.Polite));
        }
        catch (Exception exception)
        {
            _logger.Error(LogOperations.LogRead, exception);
        }
    }

    private void OnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        var index = EntryList.SelectedIndex;

        if (index < 0 || index >= _entries.Count)
        {
            return;
        }

        ShowDetail(DetailsOf(_entries[index]));
    }

    private string DetailsOf(LogEntry entry)
    {
        var parts = new List<string> { Describe(entry), MessageOf(entry) };

        if (!string.IsNullOrWhiteSpace(entry.Detail))
        {
            parts.Add(entry.Detail);
        }

        return string.Join(Environment.NewLine, parts);
    }

    private void ShowDetail(string text) => DetailPane.SetReadableText(text);
}
