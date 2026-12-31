using System.Text.Json;
using GhNvda.Contracts.Abstractions;

namespace GhNvda.Services.Settings;

/// <summary>
/// Settings as one JSON file in the user's AppData. Never in Program Files, never per machine, so the
/// installer can run elevated while the settings stay per user.
/// A damaged file is replaced with defaults instead of stopping the app.
///
/// Two rules the settings screen depends on:
///   every value has a default that an older file, written before the value existed, still gets;
///   a save that fails leaves the value as it was and says so through <see cref="LastSaveFailed"/>,
///   so the screen can announce the failure instead of showing a change that was never stored.
/// </summary>
public sealed class JsonAppSettings : IAppSettings
{
    /// <summary>How many days of log files are kept when the user has not chosen.</summary>
    public const int DefaultLogRetentionDays = 7;

    /// <summary>The shortest retention the app accepts, so no setting can delete today's log.</summary>
    public const int MinimumLogRetentionDays = 1;

    /// <summary>The longest retention the app accepts, so the log cannot grow without a limit.</summary>
    public const int MaximumLogRetentionDays = 365;

    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    private readonly string _path;
    private readonly object _gate = new();
    private SettingsDocument _document = new();

    /// <summary>Creates the store for one file path.</summary>
    public JsonAppSettings(string path)
    {
        _path = path;
    }

    /// <inheritdoc />
    public string? LastAccountLogin => _document.LastAccountLogin;

    /// <inheritdoc />
    public string? StartSection =>
        string.IsNullOrWhiteSpace(_document.StartSection) ? null : _document.StartSection;

    /// <inheritdoc />
    public bool WindowsNotifications => _document.WindowsNotifications ?? true;

    /// <inheritdoc />
    public bool AnnounceProgress => _document.AnnounceProgress ?? true;

    /// <inheritdoc />
    public int LogRetentionDays => ClampRetention(_document.LogRetentionDays ?? DefaultLogRetentionDays);

    /// <inheritdoc />
    public bool LastSaveFailed { get; private set; }

    /// <inheritdoc />
    public Task LoadAsync(CancellationToken ct)
    {
        lock (_gate)
        {
            try
            {
                if (File.Exists(_path))
                {
                    var json = File.ReadAllText(_path);
                    var loaded = JsonSerializer.Deserialize<SettingsDocument>(json);
                    if (loaded is not null)
                    {
                        _document = loaded;
                    }
                }
            }
            catch
            {
                _document = new SettingsDocument();
            }
        }

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task SaveAsync(CancellationToken ct)
    {
        lock (_gate)
        {
            try
            {
                var folder = Path.GetDirectoryName(_path);
                if (!string.IsNullOrEmpty(folder))
                {
                    Directory.CreateDirectory(folder);
                }

                var temporary = _path + ".tmp";
                File.WriteAllText(temporary, JsonSerializer.Serialize(_document, Options));
                File.Move(temporary, _path, overwrite: true);
                LastSaveFailed = false;
            }
            catch
            {
                // Settings that cannot be written are not worth stopping the app for, but the screen has to
                // know: a switch the user flipped and lost is exactly what a blind user cannot notice.
                LastSaveFailed = true;
            }
        }

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public async Task SetLastAccountAsync(string? login, CancellationToken ct)
    {
        _document.LastAccountLogin = login;
        await SaveAsync(ct).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task SetStartSectionAsync(string? screenId, CancellationToken ct)
    {
        var previous = _document.StartSection;
        _document.StartSection = string.IsNullOrWhiteSpace(screenId) ? null : screenId;

        await SaveAsync(ct).ConfigureAwait(false);

        if (LastSaveFailed)
        {
            _document.StartSection = previous;
        }
    }

    /// <inheritdoc />
    public async Task SetWindowsNotificationsAsync(bool enabled, CancellationToken ct)
    {
        var previous = _document.WindowsNotifications;
        _document.WindowsNotifications = enabled;

        await SaveAsync(ct).ConfigureAwait(false);

        if (LastSaveFailed)
        {
            _document.WindowsNotifications = previous;
        }
    }

    /// <inheritdoc />
    public async Task SetAnnounceProgressAsync(bool enabled, CancellationToken ct)
    {
        var previous = _document.AnnounceProgress;
        _document.AnnounceProgress = enabled;

        await SaveAsync(ct).ConfigureAwait(false);

        if (LastSaveFailed)
        {
            _document.AnnounceProgress = previous;
        }
    }

    /// <inheritdoc />
    public async Task SetLogRetentionDaysAsync(int days, CancellationToken ct)
    {
        var previous = _document.LogRetentionDays;
        _document.LogRetentionDays = ClampRetention(days);

        await SaveAsync(ct).ConfigureAwait(false);

        if (LastSaveFailed)
        {
            _document.LogRetentionDays = previous;
        }
    }

    /// <summary>Keeps a retention inside the range the log store accepts, whatever the file holds.</summary>
    public static int ClampRetention(int days) =>
        Math.Clamp(days, MinimumLogRetentionDays, MaximumLogRetentionDays);
}

/// <summary>
/// The settings file's shape. A new setting is one more nullable property with a default, nothing else:
/// a nullable property is what lets a file written by an older version still get today's default instead
/// of the CLR's zero.
///
/// It is a top-level internal type on purpose. The serializer needs a public parameterless constructor,
/// and the default constructor of a nested private type is private, so a nested shape would serialize
/// and then fail to read back: every setting would quietly return to its default on the next start.
/// </summary>
internal sealed class SettingsDocument
{
    public string? LastAccountLogin { get; set; }

    public string? StartSection { get; set; }

    public bool? WindowsNotifications { get; set; }

    public bool? AnnounceProgress { get; set; }

    public int? LogRetentionDays { get; set; }
}
