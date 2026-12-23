using System.Text;
using GhNvda.Contracts.Localization;

namespace GhNvda.Services.Assistant;

/// <summary>
/// Builds the one text block a provider receives. Both providers send the same block, so the transcript
/// behaves identically whichever company answers, and the rendering can be tested without a network.
/// </summary>
public static class AssistantPrompt
{
    /// <summary>The instruction that shapes every answer: Modern Standard Arabic, grounded in the text given.</summary>
    public const string SystemInstruction = Ar.Assistant.Prompt.System;

    /// <summary>
    /// Renders the whole conversation, plus the screen context when an action carries one. The context
    /// goes first and is labelled, so a model cannot mistake the file's own words for the user's request.
    /// </summary>
    public static string Render(IReadOnlyList<AiTurn> turns, AssistantContext? context)
    {
        ArgumentNullException.ThrowIfNull(turns);

        var builder = new StringBuilder();

        if (context is not null && !string.IsNullOrWhiteSpace(context.Text))
        {
            builder.Append(Strings.Format(Ar.Assistant.Prompt.Context, Bidi.Isolate(context.Title)));
            builder.Append(Environment.NewLine);
            builder.Append(context.Text);
            builder.Append(Environment.NewLine);
            builder.Append(Environment.NewLine);
        }

        foreach (var turn in turns)
        {
            var label = turn.Role == AiTurnRole.User
                ? Ar.Assistant.Prompt.UserLabel
                : Ar.Assistant.Prompt.AssistantLabel;

            builder.Append(label);
            builder.Append(": ");
            builder.Append(turn.Text);
            builder.Append(Environment.NewLine);
        }

        return builder.ToString().TrimEnd();
    }
}
