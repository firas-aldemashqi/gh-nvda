using GhNvda.Contracts.Localization;
using GhNvda.Contracts.Logging;
using GhNvda.Services.Code;

namespace GhNvda.Services.Assistant;

/// <summary>What one tool call produced: whether it ran, the sentence for it, and any text it returned.</summary>
public sealed record AgentToolResult(bool Ran, string Sentence, string? Text = null);

/// <summary>
/// Runs the assistant's GitHub actions. Every call passes <see cref="AgentGate"/> first, so a permission
/// the user did not grant stops it before anything is read or written; then it is logged with what it
/// did, so a wrong action can be read back afterwards; then it is carried out with the app's own
/// services and the app's own token, never with the model's credentials.
///
/// This build carries one action - reading a file - because that is the one the app's services already
/// do. The others are named and answered with one sentence that says what the assistant can do instead
/// of pretending, until the write operations they need exist. Adding one is a method and a case, and the
/// gate and the log do not change.
/// </summary>
public sealed class AgentToolRunner
{
    private readonly ICodeService _code;
    private readonly IAppLogger _logger;
    private readonly Func<AgentPermissions> _permissions;

    /// <summary>Creates the runner over the services it may use and the grants it must respect.</summary>
    public AgentToolRunner(ICodeService code, IAppLogger logger, Func<AgentPermissions> permissions)
    {
        _code = code;
        _logger = logger;
        _permissions = permissions;
    }

    /// <summary>True when this build can carry the action out at all.</summary>
    public static bool Supports(AgentToolKind tool) => tool == AgentToolKind.ReadFile;

    /// <summary>The one sentence that says what the assistant can do right now.</summary>
    public static string Availability => Ar.Agent.Tool.CanRead;

    /// <summary>Judges and, when allowed, carries out one call.</summary>
    public async Task<AgentToolResult> RunAsync(AgentToolCall call, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(call);

        var decision = AgentGate.Decide(_permissions(), call);

        if (!decision.Runs)
        {
            _logger.Warning(AssistantOperations.Chat, LogMessages.AssistantFailed, "tool:" + call.Tool + ":refused");
            return new AgentToolResult(false, decision.Sentence);
        }

        if (!Supports(call.Tool))
        {
            var sentence = Strings.Format(Ar.Agent.Tool.NotAvailable, Bidi.Isolate(call.Tool.ToString()), Availability);
            _logger.Warning(AssistantOperations.Chat, LogMessages.AssistantFailed, "tool:" + call.Tool + ":unsupported");
            return new AgentToolResult(false, sentence);
        }

        try
        {
            return await ReadFileAsync(call, ct).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            _logger.Error(AssistantOperations.Chat, exception);
            return new AgentToolResult(false, Strings.Format(Ar.Agent.Tool.Failed, Bidi.Isolate(call.Tool.ToString())));
        }
    }

    private async Task<AgentToolResult> ReadFileAsync(AgentToolCall call, CancellationToken ct)
    {
        var parts = call.Repository.Split('/', 2);

        if (parts.Length != 2 || string.IsNullOrWhiteSpace(call.Path))
        {
            return new AgentToolResult(false, Strings.Format(Ar.Agent.Tool.Failed, Bidi.Isolate(call.Tool.ToString())));
        }

        var file = await _code
            .GetFileAsync(parts[0], parts[1], call.Branch ?? "HEAD", call.Path, ct)
            .ConfigureAwait(false);

        if (file is null || string.IsNullOrWhiteSpace(file.Text))
        {
            return new AgentToolResult(true, Ar.Agent.Tool.Empty);
        }

        return new AgentToolResult(true, Strings.Format(Ar.Agent.Tool.Ran, AgentText.Change(call)), file.Text);
    }
}
