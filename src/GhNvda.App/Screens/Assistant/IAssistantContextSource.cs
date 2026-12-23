using GhNvda.Services.Assistant;

namespace GhNvda.App.Screens.Assistant;

/// <summary>
/// A screen that can hand the assistant the text the user is looking at. The shell keeps the last one
/// it saw, so opening the assistant does not lose the file or the diff the three ready actions work on.
/// A screen that has nothing to give simply does not implement this.
/// </summary>
public interface IAssistantContextSource
{
    /// <summary>The text on this screen, or null when there is nothing worth sending.</summary>
    AssistantContext? CurrentContext { get; }
}
