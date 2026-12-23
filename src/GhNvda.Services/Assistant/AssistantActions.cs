using GhNvda.Contracts.Localization;

namespace GhNvda.Services.Assistant;

/// <summary>What the three ready actions work on.</summary>
public enum AssistantActionKind
{
    /// <summary>Explain the file the user has open.</summary>
    ExplainFile,

    /// <summary>Summarize the diff the user is looking at.</summary>
    SummarizeDiff,

    /// <summary>Draft a commit message from that diff.</summary>
    CommitMessage,
}

/// <summary>Which screen the context came from. It decides which of the three actions can run.</summary>
public enum AssistantContextKind
{
    /// <summary>An open file's text.</summary>
    File,

    /// <summary>A commit's diff.</summary>
    Diff,
}

/// <summary>
/// What the user is looking at, as the assistant may use it: a short title for the sentences and the
/// text itself. It is read from the screen that owns it and is never collected in the background.
/// </summary>
public sealed record AssistantContext(AssistantContextKind Kind, string Title, string Text);

/// <summary>
/// The three ready-made actions. Each one is a fixed Arabic instruction plus the text already on the
/// screen, which travels as the request's context block. Nothing here runs on its own: an action runs
/// when the user presses its button, and the screen says what it is about to send before it sends it.
/// </summary>
public static class AssistantActions
{
    /// <summary>The instruction one action sends as its message.</summary>
    public static string Instruction(AssistantActionKind kind) => kind switch
    {
        AssistantActionKind.ExplainFile => Ar.Assistant.Prompt.ExplainFile,
        AssistantActionKind.SummarizeDiff => Ar.Assistant.Prompt.SummarizeDiff,
        _ => Ar.Assistant.Prompt.CommitMessage,
    };

    /// <summary>The Arabic name of the action's button.</summary>
    public static string Title(AssistantActionKind kind) => kind switch
    {
        AssistantActionKind.ExplainFile => Ar.Assistant.Action.ExplainFile,
        AssistantActionKind.SummarizeDiff => Ar.Assistant.Action.SummarizeDiff,
        _ => Ar.Assistant.Action.CommitMessage,
    };

    /// <summary>True when this action has something to work on.</summary>
    public static bool CanRun(AssistantActionKind kind, AssistantContext? context)
    {
        if (context is null || string.IsNullOrWhiteSpace(context.Text))
        {
            return false;
        }

        return kind switch
        {
            AssistantActionKind.ExplainFile => context.Kind == AssistantContextKind.File,
            _ => context.Kind == AssistantContextKind.Diff,
        };
    }

    /// <summary>
    /// What is about to be sent, said in one sentence before it is sent: what kind of text, and where it
    /// came from. The text itself is never read out, because a file or a diff read aloud would bury the
    /// one sentence that matters.
    /// </summary>
    public static string About(AssistantActionKind kind, AssistantContext context, AiProviderId provider)
    {
        ArgumentNullException.ThrowIfNull(context);

        var what = kind == AssistantActionKind.ExplainFile
            ? Strings.Format(Ar.Assistant.Action.What.File, Bidi.Isolate(context.Title))
            : Ar.Assistant.Action.What.Diff;

        return Strings.Format(Ar.Assistant.Action.About, what, AssistantText.ProviderName(provider));
    }
}
