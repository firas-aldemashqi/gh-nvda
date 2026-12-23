namespace GhNvda.Services.Assistant;

/// <summary>
/// The assistant providers this app can reach, in the order the user asked for. The order is the
/// default preference, not a promise that every one of them works: <see cref="AiProviders"/> says which
/// ones this build carries.
/// </summary>
public enum AiProviderId
{
    /// <summary>
    /// No provider chosen. This is where every install starts: the assistant answers nothing until the
    /// user picks one, and nothing is sent, no key is read and no request is made while this is selected.
    /// </summary>
    None,

    /// <summary>GitHub Copilot. Needs no key of its own: it uses the signed-in account.</summary>
    Copilot,

    /// <summary>Google Gemini, through a key created in AI Studio.</summary>
    Google,

    /// <summary>OpenRouter, through an OpenAI-compatible endpoint and a key.</summary>
    OpenRouter,
}

/// <summary>Who said one line of the conversation.</summary>
public enum AiTurnRole
{
    /// <summary>The person using the app.</summary>
    User,

    /// <summary>The provider's answer.</summary>
    Assistant,
}

/// <summary>One line of the conversation. The transcript is a list of these and nothing else.</summary>
public sealed record AiTurn(AiTurnRole Role, string Text);

/// <summary>One model a provider offers. The id is what a request carries; the name is what a reader hears.</summary>
public sealed record AiModel(string Id, string DisplayName);

/// <summary>What one provider's model list answered.</summary>
public sealed record AiModelCatalogue(IReadOnlyList<AiModel> Models)
{
    /// <summary>A catalogue with nothing in it, for a provider that could not answer.</summary>
    public static AiModelCatalogue Empty { get; } = new(Array.Empty<AiModel>());
}

/// <summary>
/// One request, already rendered: the model to use, the instruction that shapes every answer, and the
/// whole conversation as one text block. Rendering once in <see cref="AssistantPrompt"/> is what lets
/// two providers with different wire shapes send the same conversation.
/// </summary>
public sealed record AiRequest(string Model, string SystemInstruction, string Input);

/// <summary>Why an assistant request did not produce an answer.</summary>
public enum AiFailureKind
{
    /// <summary>No key is stored for the provider, so nothing was sent.</summary>
    MissingKey,

    /// <summary>The provider is not part of this build.</summary>
    Unavailable,

    /// <summary>The key was rejected.</summary>
    InvalidKey,

    /// <summary>The account is not entitled to this provider or model.</summary>
    Entitlement,

    /// <summary>The account's quota is spent, or its credits ran out.</summary>
    Quota,

    /// <summary>Too many requests in a short time. Waiting fixes this one.</summary>
    RateLimited,

    /// <summary>The model is not available to this account.</summary>
    ModelUnavailable,

    /// <summary>The request itself was refused.</summary>
    InvalidRequest,

    /// <summary>The machine could not reach the provider.</summary>
    Network,

    /// <summary>The provider answered with a server error.</summary>
    Server,

    /// <summary>The user stopped it.</summary>
    Cancelled,

    /// <summary>Anything the classifier could not place.</summary>
    Unknown,
}

/// <summary>
/// One classified failure. <see cref="Detail"/> is developer text from the provider and belongs in the
/// log only: no screen, dialog or announcement may print it, exactly as <c>GitHubError.Detail</c> is
/// handled. The two flags below are what the fallback rules read.
/// </summary>
public sealed record AiFailure(AiFailureKind Kind, int? StatusCode = null, string? Detail = null)
{
    /// <summary>
    /// True when trying the next model of the same provider could succeed: a spent quota, an
    /// entitlement that covers some models and not others, a rejected key, a model this account cannot
    /// see. This is the user's first fallback rule.
    /// </summary>
    public bool FallsBackToAnotherModel => Kind is AiFailureKind.Quota
        or AiFailureKind.Entitlement
        or AiFailureKind.InvalidKey
        or AiFailureKind.ModelUnavailable;

    /// <summary>
    /// True when this failure is evidence that the whole company is used up, which is the only thing
    /// that may lead to asking about another company. A rate limit is deliberately not here: it clears
    /// by itself, so it must never push the user off a provider.
    /// </summary>
    public bool CountsAsProviderExhausted => Kind is AiFailureKind.Quota
        or AiFailureKind.Entitlement
        or AiFailureKind.InvalidKey;
}

/// <summary>One classified failure, thrown from a provider and caught by the session.</summary>
public sealed class AiProviderException : Exception
{
    /// <summary>Creates the exception around its classified failure.</summary>
    public AiProviderException(AiFailure failure)
        : base(failure.Kind.ToString())
    {
        Failure = failure;
    }

    /// <summary>The classified failure. Its detail is for the log.</summary>
    public AiFailure Failure { get; }
}
