using System.Text;
using GhNvda.Contracts.Localization;

namespace GhNvda.Services.Assistant;

/// <summary>
/// Every sentence the assistant says, in one place, so the wording is testable without a window and the
/// status line, the announcement and the transcript cannot drift apart.
///
/// The rules this file keeps: Modern Standard Arabic only, every sentence has a verb, numbers are Latin
/// digits through <see cref="ArabicFormat"/>, and every Latin value (a provider name, a model id, a file
/// name) is wrapped by <see cref="Bidi.Isolate"/> so it keeps its own order inside the Arabic sentence.
/// </summary>
public static class AssistantText
{
    /// <summary>How much of a turn a transcript row shows before it is cut.</summary>
    private const int RowLength = 70;

    /// <summary>A provider's name, ready to sit inside an Arabic sentence.</summary>
    public static string ProviderName(AiProviderId provider) => Bidi.Isolate(AiProviders.Get(provider).DisplayName);

    /// <summary>The one sentence for a classified failure, naming what happened and what can be done.</summary>
    public static string Failure(AiFailure failure, AiProviderId provider, string? model = null)
    {
        ArgumentNullException.ThrowIfNull(failure);

        return failure.Kind switch
        {
            AiFailureKind.MissingKey => Strings.Format(Ar.Assistant.Error.MissingKey, ProviderName(provider)),
            AiFailureKind.Unavailable => Strings.Format(Ar.Assistant.Error.Unavailable, ProviderName(provider)),
            AiFailureKind.InvalidKey => Strings.Format(Ar.Assistant.Error.InvalidKey, ProviderName(provider)),
            AiFailureKind.Entitlement => Strings.Format(Ar.Assistant.Error.Entitlement, ProviderName(provider)),
            AiFailureKind.Quota => Strings.Format(Ar.Assistant.Error.Quota, ProviderName(provider)),
            AiFailureKind.RateLimited => Strings.Format(Ar.Assistant.Error.RateLimited, ProviderName(provider)),
            AiFailureKind.ModelUnavailable => Strings.Format(Ar.Assistant.Error.ModelUnavailable, Bidi.Isolate(model ?? AiProviders.Get(provider).DisplayName)),
            AiFailureKind.InvalidRequest => Strings.Format(Ar.Assistant.Error.InvalidRequest, ProviderName(provider)),
            AiFailureKind.Network => Strings.Format(Ar.Assistant.Error.Network, ProviderName(provider)),
            AiFailureKind.Server => Strings.Format(Ar.Assistant.Error.Server, ProviderName(provider)),
            _ => Ar.Assistant.Error.Unknown,
        };
    }

    /// <summary>Announced once when an answer starts, never once per token.</summary>
    public static string Started(AiProviderId provider) =>
        Strings.Format(Ar.Assistant.Stream.Started, ProviderName(provider));

    /// <summary>The row sentence for one turn: who said it and the beginning of what they said.</summary>
    public static string Row(AiTurn turn)
    {
        ArgumentNullException.ThrowIfNull(turn);

        var summary = Bidi.Isolate(Summarize(turn.Text));
        return turn.Role == AiTurnRole.User
            ? Strings.Format(Ar.Assistant.Turn.User, summary)
            : Strings.Format(Ar.Assistant.Turn.Assistant, summary);
    }

    /// <summary>The question that must be answered before the app changes company.</summary>
    public static string SwitchQuestion(AiProviderId from, AiProviderId to) =>
        Strings.Format(Ar.Assistant.Switch.Question, ProviderName(from), ProviderName(to));

    /// <summary>The question for a company that cannot be used at all, rather than one that is used up.</summary>
    public static string MissingQuestion(AiProviderId from, AiProviderId to) =>
        Strings.Format(Ar.Assistant.Switch.MissingQuestion, ProviderName(from), ProviderName(to));

    /// <summary>What the user is told after refusing to move.</summary>
    public static string SwitchDeclined(AiProviderId provider) =>
        Strings.Format(Ar.Assistant.Switch.Declined, ProviderName(provider));

    /// <summary>What the user is told after agreeing to move.</summary>
    public static string SwitchDone(AiProviderId provider) =>
        Strings.Format(Ar.Assistant.Switch.Done, ProviderName(provider));

    /// <summary>When the used-up company has no configured alternative at all.</summary>
    public static string NoAlternative(AiProviderId provider) =>
        Strings.Format(Ar.Assistant.Switch.NoAlternative, ProviderName(provider));

    /// <summary>When the unusable company has no configured alternative at all.</summary>
    public static string NoAlternativeMissing(AiProviderId provider) =>
        Strings.Format(Ar.Assistant.Switch.NoAlternativeMissing, ProviderName(provider));

    /// <summary>A catalogue load that found models.</summary>
    public static string ModelsLoaded(int count) => Strings.Format(Ar.Assistant.Settings.ModelsLoaded, count);

    /// <summary>The first line of a turn, cut to one readable row.</summary>
    private static string Summarize(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return string.Empty;
        }

        var line = text.Replace("\r", " ", StringComparison.Ordinal).Replace("\n", " ", StringComparison.Ordinal).Trim();

        while (line.Contains("  ", StringComparison.Ordinal))
        {
            line = line.Replace("  ", " ", StringComparison.Ordinal);
        }

        return line.Length <= RowLength ? line : line[..RowLength] + "…";
    }
}
