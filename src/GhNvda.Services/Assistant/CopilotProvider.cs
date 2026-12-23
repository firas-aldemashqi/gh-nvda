using System.Runtime.CompilerServices;
using GhNvda.Contracts.Localization;
using GhNvda.Contracts.Models;
using GhNvda.Services.Api;
using Microsoft.Copilot;
using Microsoft.Copilot.Rpc;

namespace GhNvda.Services.Assistant;

/// <summary>
/// GitHub Copilot, through the official SDK, with the account the app already holds: no separate sign-in
/// and no key of its own.
///
/// Two things make it fit this app:
/// <list type="bullet">
/// <item>The runtime is not in the build. The package is referenced with <c>CopilotSkipCliDownload</c>,
/// and <see cref="CopilotRuntimeInstaller"/> puts the bundle under the user's AppData on demand. This
/// provider points the SDK at that folder through <c>COPILOT_CLI_PATH</c> before the first client is
/// created - the mechanism the package documents for a non-default runtime entrypoint, and the one that
/// was verified to start the client from a bundle outside the app.</item>
/// <item>Nothing the model asks for runs. The session is created with every permission request rejected
/// and every tool call denied, both through <see cref="BuiltInToolGate"/>, so Copilot's own first-party
/// tools - file reads, shell commands - cannot reach the machine. The GitHub actions the user granted are
/// not Copilot's tools at all: they are the app's own operations, and they go through
/// <see cref="AgentGate"/> like every other provider's.</item>
/// </list>
///
/// The answer arrives whole: the SDK reports the assistant's message as one event at the end of the
/// turn, so this provider yields one delta. The screen says so rather than pretending to stream.
/// </summary>
public sealed class CopilotProvider : IAiProvider
{
    /// <summary>The model id that means "whatever this account's Copilot picks".</summary>
    public const string AutoModel = "auto";

    private readonly IAccessTokenProvider _tokens;
    private readonly Func<string?> _runtimePath;
    private readonly SemaphoreSlim _gate = new(1, 1);

    private CopilotClient? _client;
    private string? _clientToken;

    /// <summary>Creates the provider over the app's token session and the installed runtime's path.</summary>
    public CopilotProvider(IAccessTokenProvider tokens, Func<string?> runtimePath)
    {
        _tokens = tokens;
        _runtimePath = runtimePath;
    }

    /// <inheritdoc />
    public AiProviderId Id => AiProviderId.Copilot;

    /// <summary>True once the runtime bundle is installed; until then this provider cannot answer.</summary>
    public bool Available => !string.IsNullOrWhiteSpace(_runtimePath());

    /// <inheritdoc />
    public bool RequiresKey => false;

    /// <summary>
    /// Copilot picks the model for the account, so the catalogue is the one entry that says so. The list
    /// is not invented per account: it is the truth about this provider, which chooses server-side.
    /// </summary>
    public Task<AiModelCatalogue> ListModelsAsync(string? secret, CancellationToken ct) =>
        Task.FromResult(new AiModelCatalogue(new[] { new AiModel(AutoModel, Ar.Assistant.Copilot.AutoModel) }));

    /// <inheritdoc />
    public async IAsyncEnumerable<string> StreamAsync(
        AiRequest request,
        string? secret,
        [EnumeratorCancellation] CancellationToken ct)
    {
        var answer = await AskAsync(request, ct).ConfigureAwait(false);
        yield return answer;
    }

    /// <summary>One turn: start the client if it is not running, send, and wait for the answer.</summary>
    private async Task<string> AskAsync(AiRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);

        var runtime = _runtimePath();

        if (string.IsNullOrWhiteSpace(runtime))
        {
            throw new AiProviderException(new AiFailure(AiFailureKind.Unavailable));
        }

        string token;

        try
        {
            token = await _tokens.GetTokenAsync(ct).ConfigureAwait(false);
        }
        catch (GitHubException)
        {
            throw new AiProviderException(new AiFailure(AiFailureKind.MissingKey));
        }

        CopilotClient client;

        try
        {
            client = await ClientAsync(token, runtime, ct).ConfigureAwait(false);
        }
        catch (AiProviderException)
        {
            throw;
        }
        catch (Exception exception)
        {
            throw new AiProviderException(AiFailureClassifier.FromException(exception));
        }

        // PermissionDecision is marked for evaluation by the package itself, and its Reject is the only
        // way to refuse a request without approving it. The suppression is here, on this one line, so the
        // rest of the file keeps the analyzer.
#pragma warning disable MCPSDK001
        var options = new CreateSessionOptions
        {
            Permissions = new SessionPermissionOptions
            {
                // Every permission request is refused. This is the second of the two refusal points.
                OnRequest = (_, _) => Task.FromResult(PermissionDecision.Reject(BuiltInToolGate.RefusalReason(null))),
            },
            Hooks = new SessionHookOptions
            {
                Handlers = new SessionHooks
                {
                    // Every tool call is denied before it runs. This is the first refusal point.
                    OnPreToolUse = (input, _) => Task.FromResult<PreToolUseHookOutput?>(new PreToolUseHookOutput
                    {
                        PermissionDecision = "deny",
                        PermissionDecisionReason = BuiltInToolGate.RefusalReason(input.ToolName),
                    }),
                },
            },
        };

        if (!string.Equals(request.Model, AutoModel, StringComparison.Ordinal))
        {
            options.Model = request.Model;
        }

        if (!string.IsNullOrWhiteSpace(request.SystemInstruction))
        {
            options.SystemMessage = new SystemMessageConfig { Content = request.SystemInstruction };
        }

        await using var session = await client.CreateSessionAsync(options, ct).ConfigureAwait(false);

        var answer = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);

        using var subscription = session.On<SessionEvent>(evt =>
        {
            switch (evt)
            {
                case AssistantMessageEvent message:
                    answer.TrySetResult(message.Data?.Content ?? string.Empty);
                    break;

                case SessionIdleEvent:
                    answer.TrySetResult(string.Empty);
                    break;

                case SessionErrorEvent error:
                    answer.TrySetException(new AiProviderException(
                        new AiFailure(AiFailureKind.Unknown, null, error.Type)));
                    break;
            }
        });

        try
        {
            await session.SendAsync(new MessageOptions { Prompt = request.Input }, ct).ConfigureAwait(false);
            return await answer.Task.WaitAsync(ct).ConfigureAwait(false);
        }
#pragma warning restore MCPSDK001

        catch (OperationCanceledException)
        {
            throw;
        }
        catch (AiProviderException)
        {
            throw;
        }
        catch (Exception exception)
        {
            throw new AiProviderException(AiFailureClassifier.FromException(exception));
        }
    }

    /// <summary>
    /// One client per token: it loads the native runtime, so it is started once and reused. A new token
    /// replaces it, and the runtime path is set before the first start because the SDK reads it then.
    /// </summary>
    private async Task<CopilotClient> ClientAsync(string token, string runtime, CancellationToken ct)
    {
        await _gate.WaitAsync(ct).ConfigureAwait(false);

        try
        {
            if (_client is not null && string.Equals(_clientToken, token, StringComparison.Ordinal))
            {
                return _client;
            }

            if (_client is not null)
            {
                try
                {
                    await _client.StopAsync().ConfigureAwait(false);
                }
                catch (Exception exception) when (exception is InvalidOperationException or ObjectDisposedException)
                {
                    // A client that cannot be stopped is replaced anyway.
                }

                await _client.DisposeAsync().ConfigureAwait(false);
                _client = null;
            }

            Environment.SetEnvironmentVariable("COPILOT_CLI_PATH", runtime);

            var client = new CopilotClient(new CopilotClientOptions
            {
                Mode = CopilotClientMode.CodingAgent,
                GitHub = new ClientGitHubOptions
                {
                    Token = token,
                    UseLoggedInUser = false,
                },
            });

            await client.StartAsync(ct).ConfigureAwait(false);

            _client = client;
            _clientToken = token;

            return client;
        }
        finally
        {
            _gate.Release();
        }
    }
}
