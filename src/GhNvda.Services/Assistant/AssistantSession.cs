using System.Text;
using GhNvda.Contracts.Abstractions;
using GhNvda.Contracts.Localization;
using GhNvda.Contracts.Logging;
using GhNvda.Services.Credentials;

namespace GhNvda.Services.Assistant;

/// <summary>How one assistant turn ended.</summary>
public enum AssistantOutcome
{
    /// <summary>An answer arrived in full.</summary>
    Completed,

    /// <summary>The user stopped it, and whatever had arrived was kept.</summary>
    Stopped,

    /// <summary>It failed, and the sentence in the result says why.</summary>
    Failed,

    /// <summary>This company cannot answer, and a different one could: the result carries the question.</summary>
    OfferSwitch,

    /// <summary>The assistant is switched off.</summary>
    Disabled,

    /// <summary>There was nothing to send.</summary>
    Empty,
}

/// <summary>One model that was tried and why it did not answer.</summary>
public sealed record AssistantAttempt(AiProviderId Provider, string Model, AiFailure Failure);

/// <summary>
/// What one send produced. <see cref="Message"/> is the Arabic sentence the screen shows and announces,
/// built here so the screen never invents wording, and <see cref="Reply"/> is the answer's text when
/// there is one.
/// </summary>
public sealed record AssistantTurnResult(
    AssistantOutcome Outcome,
    string Message,
    AiProviderId Provider,
    string? Reply = null,
    string? Model = null,
    AiFailure? Failure = null,
    AiProviderId? SwitchTo = null,
    string? SwitchQuestion = null,
    IReadOnlyList<AssistantAttempt>? Attempts = null)
{
    /// <summary>True when the screen must ask the yes or no question before anything changes.</summary>
    public bool OffersSwitch => Outcome == AssistantOutcome.OfferSwitch && SwitchTo is not null;
}

/// <summary>The result of reading a provider's model catalogue.</summary>
public sealed record AssistantModelsResult(bool Ok, int Count, AiFailure? Failure);

/// <summary>
/// One conversation, and the rules that decide who answers it.
///
/// The user's fallback rules are implemented here and nowhere else:
/// <list type="number">
/// <item>A model that fails for entitlement, quota or a rejected key is followed by the next model of
/// the same company, without asking. The order is the one the settings show.</item>
/// <item>Only when every model of that company has failed that way does the session report
/// <see cref="AssistantOutcome.OfferSwitch"/> with a question. It never moves on its own.</item>
/// <item>A refusal leaves the user where they were, with a sentence saying what they can do.</item>
/// </list>
///
/// Two more rules are structural rather than stated: nothing is sent when the assistant is off, when
/// there is no text, or when the provider has no key — those are answered without a request. And the
/// whole conversation is sent with every turn, so switching model or company keeps it.
/// </summary>
public sealed class AssistantSession
{
    private readonly IReadOnlyDictionary<AiProviderId, IAiProvider> _providers;
    private readonly ProtectedFileSecretStore _secrets;
    private readonly AssistantSettingsStore _settings;
    private readonly IAppLogger _logger;
    private readonly List<AiTurn> _turns = new();

    /// <summary>Creates the session over the providers this build carries and the stores it reads.</summary>
    public AssistantSession(
        IEnumerable<IAiProvider> providers,
        ProtectedFileSecretStore secrets,
        AssistantSettingsStore settings,
        IAppLogger logger)
    {
        ArgumentNullException.ThrowIfNull(providers);

        _providers = providers.ToDictionary(provider => provider.Id);
        _secrets = secrets;
        _settings = settings;
        _logger = logger;
    }

    /// <summary>
    /// The installer for the Copilot runtime, when this build carries one. The screen asks it for the two
    /// sizes before anything is fetched, and for the install itself; the provider only ever reads the
    /// path it produces.
    /// </summary>
    public CopilotRuntimeInstaller? CopilotInstaller { get; init; }

    /// <summary>
    /// The runner that carries out a tool call. When it is set and the provider can ask for a tool, a
    /// message may take a few rounds: the model asks, the runner judges and runs, the result goes back,
    /// and the answer follows. Copilot never gets here, because it is not a tool provider.
    /// </summary>
    public AgentToolRunner? Tools { get; set; }

    /// <summary>The settings the screen edits.</summary>
    public AssistantSettings Settings => _settings.Settings;

    /// <summary>The conversation so far, oldest first.</summary>
    public IReadOnlyList<AiTurn> Turns => _turns;

    /// <summary>The company that will answer, which is the one the settings name.</summary>
    public AiProviderId ActiveProvider => Settings.ActiveProviderId;

    /// <summary>Forgets the conversation. The settings and the keys are untouched.</summary>
    public void Clear() => _turns.Clear();

    /// <summary>
    /// True when a key is stored for this provider. It answers from the file's existence and never
    /// reads the key, which is what lets the screen say whether one is configured without ever holding it.
    /// </summary>
    public bool HasKey(AiProviderId provider)
    {
        var info = AiProviders.Get(provider);
        return info.SecretName is { Length: > 0 } && _secrets.Exists(info.SecretName);
    }

    /// <summary>Writes the assistant settings, for a change the screen made directly on them.</summary>
    public Task SaveSettingsAsync(CancellationToken ct) => _settings.SaveAsync(ct);

    /// <summary>True when the provider is usable as far as this app can tell without asking it.</summary>
    public async Task<bool> IsConfiguredAsync(AiProviderId provider)
    {
        var info = AiProviders.Get(provider);

        if (provider == AiProviderId.None
            || !info.AvailableInThisBuild
            || !_providers.TryGetValue(provider, out var implementation)
            || !implementation.Available)
        {
            return false;
        }

        if (!implementation.RequiresKey || info.SecretName is not { Length: > 0 })
        {
            return true;
        }

        return await _secrets.ExistsAsync(info.SecretName).ConfigureAwait(false);
    }

    /// <summary>Saves or replaces one provider's key, encrypted for this Windows account.</summary>
    public async Task SaveKeyAsync(AiProviderId provider, string key, CancellationToken ct)
    {
        var info = AiProviders.Get(provider);

        if (info.SecretName is not { Length: > 0 })
        {
            return;
        }

        await _secrets.SaveAsync(info.SecretName, key).ConfigureAwait(false);
        _logger.Info(AssistantOperations.Key);
    }

    /// <summary>Removes one provider's key.</summary>
    public async Task RemoveKeyAsync(AiProviderId provider, CancellationToken ct)
    {
        var info = AiProviders.Get(provider);

        if (info.SecretName is not { Length: > 0 })
        {
            return;
        }

        await _secrets.DeleteAsync(info.SecretName).ConfigureAwait(false);
        _logger.Info(AssistantOperations.Key);
    }

    /// <summary>Makes one provider the active one and remembers it.</summary>
    public async Task SetProviderAsync(AiProviderId provider, CancellationToken ct)
    {
        Settings.ActiveProvider = AiProviders.Get(provider).Key;
        await _settings.SaveAsync(ct).ConfigureAwait(false);
    }

    /// <summary>Switches the assistant on or off and remembers it.</summary>
    public async Task SetEnabledAsync(bool enabled, CancellationToken ct)
    {
        Settings.Enabled = enabled;
        await _settings.SaveAsync(ct).ConfigureAwait(false);
    }

    /// <summary>Reads one provider's model catalogue and stores it as the order to try.</summary>
    public async Task<AssistantModelsResult> LoadModelsAsync(AiProviderId provider, CancellationToken ct)
    {
        var info = AiProviders.Get(provider);

        if (!info.AvailableInThisBuild || !_providers.TryGetValue(provider, out var implementation) || !implementation.Available)
        {
            return new AssistantModelsResult(false, 0, new AiFailure(AiFailureKind.Unavailable));
        }

        var secret = await SecretForAsync(implementation, info).ConfigureAwait(false);

        if (implementation.RequiresKey && string.IsNullOrWhiteSpace(secret))
        {
            return new AssistantModelsResult(false, 0, new AiFailure(AiFailureKind.MissingKey));
        }

        try
        {
            var catalogue = await implementation.ListModelsAsync(secret, ct).ConfigureAwait(false);
            var ids = catalogue.Models.Select(model => model.Id).ToList();

            Settings.SetModels(provider, ids);
            await _settings.SaveAsync(ct).ConfigureAwait(false);

            return new AssistantModelsResult(true, ids.Count, null);
        }
        catch (AiProviderException failure)
        {
            Record(provider, failure.Failure);
            return new AssistantModelsResult(false, 0, failure.Failure);
        }
        catch (Exception exception) when (exception is HttpRequestException or IOException)
        {
            var failure = AiFailureClassifier.FromException(exception);
            Record(provider, failure);
            return new AssistantModelsResult(false, 0, failure);
        }
    }

    /// <summary>
    /// Sends one message and streams the answer. <paramref name="onDelta"/> receives each piece of text
    /// on the caller's context; the screen collects it and shows it once, so a reader is not interrupted
    /// per token.
    /// </summary>
    public Task<AssistantTurnResult> SendAsync(
        string text,
        AssistantContext? context,
        Action<string>? onDelta,
        CancellationToken ct)
    {
        if (!Settings.Enabled)
        {
            return Task.FromResult(new AssistantTurnResult(AssistantOutcome.Disabled, Ar.Assistant.Error.Disabled, ActiveProvider));
        }

        var message = (text ?? string.Empty).Trim();

        if (message.Length == 0)
        {
            return Task.FromResult(new AssistantTurnResult(AssistantOutcome.Empty, Ar.Assistant.Error.EmptyMessage, ActiveProvider));
        }

        _turns.Add(new AiTurn(AiTurnRole.User, message));

        return DeliverAsync(context, onDelta, ct);
    }

    /// <summary>
    /// Sends the last message again, after the user agreed to change company. The conversation is not
    /// duplicated: the user's turn is already in the transcript.
    /// </summary>
    public Task<AssistantTurnResult> ResendAsync(AssistantContext? context, Action<string>? onDelta, CancellationToken ct) =>
        DeliverAsync(context, onDelta, ct);

    /// <summary>The provider that would answer next: the first configured one that is not the current.</summary>
    public async Task<AiProviderId?> NextConfiguredAsync(AiProviderId current)
    {
        foreach (var info in AiProviders.All)
        {
            if (info.Id == current)
            {
                continue;
            }

            if (await IsConfiguredAsync(info.Id).ConfigureAwait(false))
            {
                return info.Id;
            }
        }

        return null;
    }

    private async Task<AssistantTurnResult> DeliverAsync(AssistantContext? context, Action<string>? onDelta, CancellationToken ct)
    {
        var provider = ActiveProvider;
        var info = AiProviders.Get(provider);
        var attempts = new List<AssistantAttempt>();

        if (provider == AiProviderId.None)
        {
            return new AssistantTurnResult(AssistantOutcome.Disabled, Ar.Assistant.Error.NoProvider, provider);
        }

        if (!_providers.TryGetValue(provider, out var implementation) || !implementation.Available)
        {
            return await OfferSwitchAsync(provider, new AiFailure(AiFailureKind.Unavailable), attempts).ConfigureAwait(false);
        }

        var secret = await SecretForAsync(implementation, info).ConfigureAwait(false);

        if (implementation.RequiresKey && string.IsNullOrWhiteSpace(secret))
        {
            return await OfferSwitchAsync(provider, new AiFailure(AiFailureKind.MissingKey), attempts).ConfigureAwait(false);
        }

        var models = Settings.ModelsFor(provider);

        if (models.Count == 0)
        {
            // The user pressed send before any catalogue was read. Reading it here is still a step the
            // user asked for, and it saves them from a dead end on the first use.
            var loaded = await LoadModelsAsync(provider, ct).ConfigureAwait(false);

            if (!loaded.Ok)
            {
                var failure = loaded.Failure ?? new AiFailure(AiFailureKind.Unknown);
                return await OfferSwitchAsync(provider, failure, attempts).ConfigureAwait(false);
            }

            models = Settings.ModelsFor(provider);

            if (models.Count == 0)
            {
                return new AssistantTurnResult(
                    AssistantOutcome.Failed,
                    Ar.Assistant.Settings.ModelsEmpty,
                    provider,
                    Failure: new AiFailure(AiFailureKind.ModelUnavailable));
            }
        }

        var input = AssistantPrompt.Render(_turns, context);

        foreach (var model in models)
        {
            ct.ThrowIfCancellationRequested();

            var request = new AiRequest(model, AssistantPrompt.SystemInstruction, input);
            var builder = new StringBuilder();

            try
            {
                if (Tools is not null && implementation is IAiToolProvider toolProvider)
                {
                    await RunWithToolsAsync(toolProvider, request, secret, builder, onDelta, ct).ConfigureAwait(true);
                }
                else
                {
                    await foreach (var delta in implementation.StreamAsync(request, secret, ct).ConfigureAwait(true))
                    {
                        builder.Append(delta);
                        onDelta?.Invoke(delta);
                    }
                }
            }
            catch (OperationCanceledException)
            {
                var partial = builder.Length > 0 ? builder.ToString() : null;

                if (partial is not null)
                {
                    _turns.Add(new AiTurn(AiTurnRole.Assistant, partial));
                }

                return new AssistantTurnResult(AssistantOutcome.Stopped, Ar.Assistant.Status.Stopped, provider, partial, model, Attempts: attempts);
            }
            catch (AiProviderException failure)
            {
                attempts.Add(new AssistantAttempt(provider, model, failure.Failure));
                Record(provider, failure.Failure);

                if (failure.Failure.FallsBackToAnotherModel)
                {
                    continue;
                }

                return new AssistantTurnResult(
                    AssistantOutcome.Failed,
                    AssistantText.Failure(failure.Failure, provider, model),
                    provider,
                    Model: model,
                    Failure: failure.Failure,
                    Attempts: attempts);
            }
            catch (Exception exception) when (exception is HttpRequestException or IOException)
            {
                var failure = AiFailureClassifier.FromException(exception);
                attempts.Add(new AssistantAttempt(provider, model, failure));
                Record(provider, failure);

                return new AssistantTurnResult(
                    AssistantOutcome.Failed,
                    AssistantText.Failure(failure, provider, model),
                    provider,
                    Model: model,
                    Failure: failure,
                    Attempts: attempts);
            }

            if (builder.Length == 0)
            {
                // A stream that carried no text is not an answer. It is not evidence that the company
                // is used up either, so it ends here instead of pushing the user to another provider.
                var failure = new AiFailure(AiFailureKind.Unknown);
                attempts.Add(new AssistantAttempt(provider, model, failure));

                return new AssistantTurnResult(
                    AssistantOutcome.Failed,
                    Ar.Assistant.Error.Unknown,
                    provider,
                    Model: model,
                    Failure: failure,
                    Attempts: attempts);
            }

            var reply = builder.ToString();
            _turns.Add(new AiTurn(AiTurnRole.Assistant, reply));

            return new AssistantTurnResult(
                AssistantOutcome.Completed,
                Ar.Assistant.Status.Finished,
                provider,
                reply,
                model,
                Attempts: attempts);
        }

        // Every model of this company failed in a way another model might not.
        var last = attempts.Count > 0 ? attempts[^1].Failure : new AiFailure(AiFailureKind.Unknown);
        return await OfferSwitchAsync(provider, last, attempts).ConfigureAwait(false);
    }

    /// <summary>
    /// One message with tools: ask, run what was asked for, send the result back, repeat until the model
    /// answers in words or the rounds run out. Every call still passes the gate inside the runner, so a
    /// permission the user did not grant is answered with the sentence naming it, and the model is told
    /// what happened instead of being left to guess. Each outcome is appended to the answer's text, so
    /// the reader hears what changed as part of the answer.
    /// </summary>
    private async Task RunWithToolsAsync(
        IAiToolProvider provider,
        AiRequest request,
        string? secret,
        StringBuilder builder,
        Action<string>? onDelta,
        CancellationToken ct)
    {
        var exchanges = new List<AiToolExchange>();

        for (var round = 0; round < AiTools.MaxRounds; round++)
        {
            ct.ThrowIfCancellationRequested();

            var steps = new List<AiStep>();

            await foreach (var step in provider
                .StreamStepsAsync(new AiToolRequest(request, AiTools.Declarations, exchanges), secret, ct)
                .ConfigureAwait(true))
            {
                steps.Add(step);
            }

            foreach (var text in steps.Select(step => step.Text).Where(text => !string.IsNullOrEmpty(text)))
            {
                builder.Append(text);
                onDelta?.Invoke(text!);
            }

            var calls = steps.Where(step => step.Call is not null).ToList();

            if (calls.Count == 0)
            {
                return;
            }

            foreach (var call in calls)
            {
                var result = await Tools!.RunAsync(call.Call!, ct).ConfigureAwait(true);

                if (builder.Length > 0)
                {
                    builder.Append('\n');
                }

                builder.Append(result.Sentence);
                exchanges.Add(new AiToolExchange(call.CallId ?? string.Empty, call.Call!, result, call.ArgumentsJson));
            }
        }
    }

    /// <summary>
    /// The company cannot answer. If another one is configured the result carries the question that must
    /// be answered first; if not, it carries the sentence that says what the user can do instead.
    /// </summary>
    private async Task<AssistantTurnResult> OfferSwitchAsync(AiProviderId provider, AiFailure failure, List<AssistantAttempt> attempts)
    {
        var message = AssistantText.Failure(failure, provider);
        var next = await NextConfiguredAsync(provider).ConfigureAwait(false);

        if (next is null)
        {
            var none = failure.Kind is AiFailureKind.MissingKey or AiFailureKind.Unavailable
                ? AssistantText.NoAlternativeMissing(provider)
                : AssistantText.NoAlternative(provider);

            return new AssistantTurnResult(AssistantOutcome.Failed, none, provider, Failure: failure, Attempts: attempts);
        }

        var question = failure.Kind is AiFailureKind.MissingKey or AiFailureKind.Unavailable
            ? AssistantText.MissingQuestion(provider, next.Value)
            : AssistantText.SwitchQuestion(provider, next.Value);

        return new AssistantTurnResult(
            AssistantOutcome.OfferSwitch,
            message,
            provider,
            Failure: failure,
            SwitchTo: next,
            SwitchQuestion: question,
            Attempts: attempts);
    }

    private Task<string?> SecretForAsync(IAiProvider implementation, AiProviderInfo info) =>
        implementation.RequiresKey && info.SecretName is { Length: > 0 }
            ? _secrets.LoadAsync(info.SecretName)
            : Task.FromResult<string?>(null);

    /// <summary>
    /// Records a failure. The provider's own words go to the log and nowhere else: no screen, dialog or
    /// announcement prints them, which is why the sentence a user hears is built from the kind alone.
    /// </summary>
    private void Record(AiProviderId provider, AiFailure failure) =>
        _logger.Warning(AssistantOperations.Chat, LogMessages.AssistantFailed, AiProviders.Get(provider).Key + ":" + failure.Kind);
}
