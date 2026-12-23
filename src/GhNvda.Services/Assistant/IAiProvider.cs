namespace GhNvda.Services.Assistant;

/// <summary>
/// One provider. Everything the app needs from a company is these two calls: what models it offers, and
/// one streamed answer. The session owns the fallback rules, so a provider never retries, never switches
/// model and never decides what the user should do next.
/// </summary>
public interface IAiProvider
{
    /// <summary>Which company this is.</summary>
    AiProviderId Id { get; }

    /// <summary>True when this build carries the provider at all. False means the screen says so and stops.</summary>
    bool Available { get; }

    /// <summary>True when the provider needs a key of its own, stored encrypted for this Windows account.</summary>
    bool RequiresKey { get; }

    /// <summary>
    /// Reads the provider's model catalogue. The list is the provider's, never a hardcoded one: model
    /// names change, and a name remembered from a document is a name that will one day be wrong.
    /// Throws <see cref="AiProviderException"/> with a classified failure.
    /// </summary>
    Task<AiModelCatalogue> ListModelsAsync(string? secret, CancellationToken ct);

    /// <summary>
    /// Streams one answer as text deltas. Throws <see cref="AiProviderException"/> with a classified
    /// failure, or <see cref="OperationCanceledException"/> when the user stopped it.
    /// </summary>
    IAsyncEnumerable<string> StreamAsync(AiRequest request, string? secret, CancellationToken ct);
}
