using System.Text.Json;

namespace GhNvda.Services.Assistant;

/// <summary>
/// The assistant's own settings. Deliberately holds no secret: the provider keys live in the encrypted
/// credential files, and this file is readable JSON in the user's AppData. What it does hold is the
/// thing the user must be able to see: which provider is active, and the order in which that provider's
/// models will be tried, so a fallback is predictable instead of a guess.
/// </summary>
public sealed class AssistantSettings
{
    /// <summary>Whether the assistant is switched on at all.</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>
    /// The active provider, by its stable key. No provider is the default: the assistant is off until
    /// the user picks one, and picking Copilot is a deliberate step because it downloads a runtime.
    /// </summary>
    public string ActiveProvider { get; set; } = "none";

    /// <summary>
    /// What the assistant is allowed to do. Stored here beside the other assistant settings, and read by
    /// the gate; there is no second copy of it anywhere.
    /// </summary>
    public AgentPermissionRecord Agent { get; set; } = new();

    /// <summary>When the user last acknowledged the periodic permissions review. Null means never.</summary>
    public DateTimeOffset? PermissionsReviewedAt { get; set; }

    /// <summary>The grants as the gate reads them.</summary>
    public AgentPermissions Permissions => Agent.ToPermissions();

    /// <summary>Replaces the grants, which is what the permissions dialog's OK does.</summary>
    public void SetPermissions(AgentPermissions permissions) => Agent = AgentPermissionRecord.From(permissions);

    /// <summary>Each provider's model ids, in the order they will be tried.</summary>
    public Dictionary<string, List<string>> ModelOrder { get; set; } = new(StringComparer.Ordinal);

    /// <summary>The active provider as an id.</summary>
    public AiProviderId ActiveProviderId => AiProviders.Parse(ActiveProvider);

    /// <summary>The ordered model ids for one provider, empty when none were loaded yet.</summary>
    public IReadOnlyList<string> ModelsFor(AiProviderId provider)
    {
        var key = AiProviders.Get(provider).Key;

        return ModelOrder.TryGetValue(key, out var models) && models is not null
            ? models
            : Array.Empty<string>();
    }

    /// <summary>Replaces one provider's model order, which is what a catalogue load does.</summary>
    public void SetModels(AiProviderId provider, IEnumerable<string> models)
    {
        ArgumentNullException.ThrowIfNull(models);

        ModelOrder[AiProviders.Get(provider).Key] = models.ToList();
    }

    /// <summary>Moves one model one place earlier, which is how the user changes what is tried first.</summary>
    public bool MoveModelUp(AiProviderId provider, int index)
    {
        var models = ModelsFor(provider).ToList();

        if (index <= 0 || index >= models.Count)
        {
            return false;
        }

        (models[index - 1], models[index]) = (models[index], models[index - 1]);
        SetModels(provider, models);
        return true;
    }

    /// <summary>Moves one model one place later.</summary>
    public bool MoveModelDown(AiProviderId provider, int index)
    {
        var models = ModelsFor(provider).ToList();

        if (index < 0 || index >= models.Count - 1)
        {
            return false;
        }

        (models[index + 1], models[index]) = (models[index], models[index + 1]);
        SetModels(provider, models);
        return true;
    }
}

/// <summary>
/// The six grants as they sit in the settings file: plain booleans, so a settings file written by this
/// version is still readable by the next one and nothing has to be inferred from a bit mask.
/// </summary>
public sealed class AgentPermissionRecord
{
    /// <summary>Merge into the default branch.</summary>
    public bool MergeDefaultBranch { get; set; }

    /// <summary>Write a file onto the default branch.</summary>
    public bool WriteDefaultBranch { get; set; }

    /// <summary>Create branches and commit to them.</summary>
    public bool BranchAndCommit { get; set; }

    /// <summary>Trigger a workflow run.</summary>
    public bool TriggerWorkflow { get; set; }

    /// <summary>Comment on an issue or a pull request.</summary>
    public bool Comment { get; set; }

    /// <summary>Read files and workflow logs.</summary>
    public bool ReadFiles { get; set; }

    /// <summary>The grants this record stands for.</summary>
    public AgentPermissions ToPermissions() => new(
        MergeDefaultBranch,
        WriteDefaultBranch,
        BranchAndCommit,
        TriggerWorkflow,
        Comment,
        ReadFiles);

    /// <summary>Records one set of grants.</summary>
    public static AgentPermissionRecord From(AgentPermissions permissions)
    {
        ArgumentNullException.ThrowIfNull(permissions);

        return new AgentPermissionRecord
        {
            MergeDefaultBranch = permissions.MergeDefaultBranch,
            WriteDefaultBranch = permissions.WriteDefaultBranch,
            BranchAndCommit = permissions.BranchAndCommit,
            TriggerWorkflow = permissions.TriggerWorkflow,
            Comment = permissions.Comment,
            ReadFiles = permissions.ReadFiles,
        };
    }
}

/// <summary>
/// Reads and writes the assistant settings file. A damaged file is replaced with defaults, like the
/// app's main settings, because a settings file must never stop the app from opening.
/// </summary>
public sealed class AssistantSettingsStore
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    private readonly string _path;

    /// <summary>Creates the store for one file path.</summary>
    public AssistantSettingsStore(string path)
    {
        _path = path;
        Settings = new AssistantSettings();
    }

    /// <summary>The settings this store holds.</summary>
    public AssistantSettings Settings { get; private set; }

    /// <summary>Reads the file, falling back to defaults.</summary>
    public Task LoadAsync(CancellationToken ct)
    {
        try
        {
            if (File.Exists(_path))
            {
                var loaded = JsonSerializer.Deserialize<AssistantSettings>(File.ReadAllText(_path));
                if (loaded is not null)
                {
                    loaded.ModelOrder ??= new Dictionary<string, List<string>>(StringComparer.Ordinal);
                    loaded.Agent ??= new AgentPermissionRecord();
                    Settings = loaded;
                }
            }
        }
        catch (Exception exception) when (exception is IOException or JsonException or UnauthorizedAccessException)
        {
            Settings = new AssistantSettings();
        }

        return Task.CompletedTask;
    }

    /// <summary>Writes the file. A write that fails is not worth stopping the screen for.</summary>
    public Task SaveAsync(CancellationToken ct)
    {
        try
        {
            var folder = Path.GetDirectoryName(_path);
            if (!string.IsNullOrEmpty(folder))
            {
                Directory.CreateDirectory(folder);
            }

            File.WriteAllText(_path, JsonSerializer.Serialize(Settings, Options));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // The in-memory settings still work for this run.
        }

        return Task.CompletedTask;
    }
}
