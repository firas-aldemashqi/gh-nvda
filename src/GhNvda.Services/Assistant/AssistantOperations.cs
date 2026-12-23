using GhNvda.Contracts.Localization;

namespace GhNvda.Services.Assistant;

/// <summary>The assistant's log operation ids, so a failure names the operation it belonged to.</summary>
public static class AssistantOperations
{
    /// <summary>One assistant turn, including every model it tried.</summary>
    public const string Chat = LogOperations.AssistantChat;

    /// <summary>Reading a provider's model catalogue.</summary>
    public const string Models = LogOperations.AssistantModels;

    /// <summary>Saving, replacing or removing a provider key.</summary>
    public const string Key = LogOperations.AssistantKey;
}
