using System.Text.Json;
using System.Text.Json.Serialization;

namespace GhNvda.Services.Notifications;

/// <summary>
/// What the background poll has already announced, so a notification is announced once and never again.
/// A plain list with a lookup set behind it: the order is what makes the cap possible, and the set is
/// what makes the check cheap.
/// </summary>
public sealed class SeenNotifications
{
    /// <summary>
    /// How many ids are remembered. Past this the oldest are dropped, which costs nothing in practice: a
    /// notification that falls out of the window is long gone from the inbox the poll reads.
    /// </summary>
    public const int MaxRemembered = 500;

    private readonly List<string> _ids = new();
    private readonly HashSet<string> _seen = new(StringComparer.Ordinal);

    /// <summary>True once a poll has completed, so the first poll can record without announcing history.</summary>
    public bool HasPolledBefore { get; set; }

    /// <summary>The remembered ids, oldest first.</summary>
    public IReadOnlyList<string> Ids => _ids;

    /// <summary>True when this id has already been handled.</summary>
    public bool IsKnown(string id) => _seen.Contains(id);

    /// <summary>Remembers one id. Returns false when it was already remembered.</summary>
    public bool Remember(string id)
    {
        if (string.IsNullOrEmpty(id) || !_seen.Add(id))
        {
            return false;
        }

        _ids.Add(id);

        while (_ids.Count > MaxRemembered)
        {
            _seen.Remove(_ids[0]);
            _ids.RemoveAt(0);
        }

        return true;
    }
}

/// <summary>Keeps the seen ids for one account between runs, so a restart does not repeat every toast.</summary>
public interface INotificationSeenStore
{
    /// <summary>Reads the state for one account. A missing or damaged file reads as empty, never as a failure.</summary>
    Task<SeenNotifications> LoadAsync(string account, CancellationToken ct);

    /// <summary>Writes the state for one account. A failure is reported to the caller, which logs it.</summary>
    Task SaveAsync(string account, SeenNotifications state, CancellationToken ct);
}

/// <summary>
/// The seen ids as one small JSON file per account under the user's AppData. Writes go through a
/// temporary file and a move, so a crash cannot leave a half-written file that reads as empty and
/// announces everything again.
/// </summary>
public sealed class FileNotificationSeenStore : INotificationSeenStore
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    private readonly string _directory;

    /// <summary>Creates the store over the folder the files live in.</summary>
    public FileNotificationSeenStore(string directory)
    {
        _directory = directory;
    }

    /// <inheritdoc />
    public Task<SeenNotifications> LoadAsync(string account, CancellationToken ct)
    {
        var state = new SeenNotifications();

        try
        {
            var path = PathFor(account);

            if (!File.Exists(path))
            {
                return Task.FromResult(state);
            }

            var document = JsonSerializer.Deserialize<SeenDocument>(File.ReadAllText(path));

            if (document is null)
            {
                return Task.FromResult(state);
            }

            state.HasPolledBefore = document.HasPolledBefore;

            foreach (var id in document.Ids ?? new List<string>())
            {
                state.Remember(id);
            }
        }
        catch
        {
            // A damaged file is an empty file: the next poll records what is there and announces nothing.
        }

        return Task.FromResult(state);
    }

    /// <inheritdoc />
    public Task SaveAsync(string account, SeenNotifications state, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(state);

        var path = PathFor(account);
        var folder = Path.GetDirectoryName(path);

        if (!string.IsNullOrEmpty(folder))
        {
            Directory.CreateDirectory(folder);
        }

        var document = new SeenDocument
        {
            HasPolledBefore = state.HasPolledBefore,
            Ids = state.Ids.ToList(),
        };

        var temporary = path + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(document, Options));
        File.Move(temporary, path, overwrite: true);

        return Task.CompletedTask;
    }

    /// <summary>One file per account, named from a sanitised login so no login can escape the folder.</summary>
    private string PathFor(string account)
    {
        var safe = new string((account ?? string.Empty)
            .Where(character => char.IsLetterOrDigit(character) || character is '-' or '_')
            .ToArray());

        if (safe.Length == 0)
        {
            safe = "account";
        }

        return Path.Combine(_directory, "notifications-" + safe + ".json");
    }

    /// <summary>The file's shape: the ids, and whether a poll has ever completed.</summary>
    private sealed class SeenDocument
    {
        [JsonPropertyName("hasPolledBefore")]
        public bool HasPolledBefore { get; set; }

        [JsonPropertyName("ids")]
        public List<string>? Ids { get; set; }
    }
}
