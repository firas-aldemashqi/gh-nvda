using GhNvda.Contracts.Localization;

namespace GhNvda.Services.Assistant;

/// <summary>
/// One provider as the rest of the app sees it: the id the settings store, the name a reader hears, the
/// name of the encrypted file its key lives in, and whether this build can reach it at all.
/// </summary>
public sealed record AiProviderInfo(
    AiProviderId Id,
    string Key,
    string DisplayName,
    bool AvailableInThisBuild,
    string? SecretName)
{
    /// <summary>True when this provider needs a key of its own, which is the same as having a secret name.</summary>
    public bool RequiresKey => SecretName is { Length: > 0 };
}

/// <summary>
/// The three providers, in the user's own order of preference. The order here is the default the
/// settings start from; the settings file can change which one is active, never what exists.
/// </summary>
public static class AiProviders
{
    /// <summary>Every provider this app knows, in the order the user named them.</summary>
    public static IReadOnlyList<AiProviderInfo> All { get; } = new[]
    {
        new AiProviderInfo(AiProviderId.None, "none", Ar.Assistant.Provider.None, AvailableInThisBuild: true, SecretName: null),
        new AiProviderInfo(AiProviderId.Google, "google", Ar.Assistant.Provider.Google, AvailableInThisBuild: true, SecretName: "assistant-google"),
        new AiProviderInfo(AiProviderId.OpenRouter, "openrouter", Ar.Assistant.Provider.OpenRouter, AvailableInThisBuild: true, SecretName: "assistant-openrouter"),

        // Copilot last, because choosing it starts a 154 MB download. Nothing prompts for that on a
        // first launch, and a user who never wants it never sees it.
        new AiProviderInfo(AiProviderId.Copilot, "copilot", Ar.Assistant.Provider.Copilot, AvailableInThisBuild: false, SecretName: null),
    };

    /// <summary>One provider's row.</summary>
    public static AiProviderInfo Get(AiProviderId id) => All.First(provider => provider.Id == id);

    /// <summary>Reads a provider back from the settings file. An unknown key is not an error, it is Copilot.</summary>
    public static AiProviderId Parse(string? key)
    {
        foreach (var provider in All)
        {
            if (string.Equals(provider.Key, key, StringComparison.OrdinalIgnoreCase))
            {
                return provider.Id;
            }
        }

        return AiProviderId.None;
    }

    /// <summary>The provider after this one in the preference order, or null when it is the last.</summary>
    public static AiProviderId? After(AiProviderId id)
    {
        for (var index = 0; index < All.Count - 1; index++)
        {
            if (All[index].Id == id)
            {
                return All[index + 1].Id;
            }
        }

        return null;
    }
}
