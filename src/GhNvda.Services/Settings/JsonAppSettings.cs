using System.Text.Json;
using GhNvda.Contracts.Abstractions;

namespace GhNvda.Services.Settings;

/// <summary>
/// Settings as one JSON file in the user's AppData. Never in Program Files, never per machine, so the
/// installer can run elevated while the settings stay per user.
/// A damaged file is replaced with defaults instead of stopping the app.
/// </summary>
public sealed class JsonAppSettings : IAppSettings
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    private readonly string _path;
    private SettingsDocument _document = new();

    /// <summary>Creates the store for one file path.</summary>
    public JsonAppSettings(string path)
    {
        _path = path;
    }

    /// <inheritdoc />
    public string? LastAccountLogin => _document.LastAccountLogin;

    /// <inheritdoc />
    public string? StartSection => _document.StartSection;

    /// <inheritdoc />
    public Task LoadAsync(CancellationToken ct)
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

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task SaveAsync(CancellationToken ct)
    {
        try
        {
            var folder = Path.GetDirectoryName(_path);
            if (!string.IsNullOrEmpty(folder))
            {
                Directory.CreateDirectory(folder);
            }

            File.WriteAllText(_path, JsonSerializer.Serialize(_document, Options));
        }
        catch
        {
            // Settings that cannot be written are not worth stopping the app for.
        }

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public async Task SetLastAccountAsync(string? login, CancellationToken ct)
    {
        _document.LastAccountLogin = login;
        await SaveAsync(ct).ConfigureAwait(false);
    }

    /// <summary>The file's shape. A new setting is one more property with a default, nothing else.</summary>
    private sealed class SettingsDocument
    {
        public string? LastAccountLogin { get; set; }

        public string? StartSection { get; set; }
    }
}
