using GhNvda.Contracts.Localization;
using GhNvda.Contracts.Logging;
using GhNvda.Contracts.Models;

namespace GhNvda.Services.Logging;

/// <summary>
/// Runs an operation between two log entries and records every failure with its details.
/// Callers use this instead of a bare try/catch, which is how the app guarantees that no failed call
/// disappears silently: if it went through here, it is in the log the user can open.
/// </summary>
public sealed class OperationRunner : IOperationRunner
{
    private readonly IAppLogger _logger;

    /// <summary>Creates a runner that writes to one log.</summary>
    public OperationRunner(IAppLogger logger)
    {
        _logger = logger;
    }

    /// <inheritdoc />
    public async Task<T> RunAsync<T>(string operation, Func<CancellationToken, Task<T>> body, CancellationToken ct)
    {
        _logger.Info(operation);

        try
        {
            var result = await body(ct).ConfigureAwait(false);
            _logger.Info(operation);
            return result;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            _logger.Warning(operation, LogMessages.Cancelled);
            throw;
        }
        catch (GitHubException failure)
        {
            _logger.Error(operation, failure.Error);
            throw;
        }
        catch (Exception exception)
        {
            _logger.Error(operation, exception);
            throw;
        }
    }

    /// <inheritdoc />
    public async Task RunAsync(string operation, Func<CancellationToken, Task> body, CancellationToken ct)
    {
        await RunAsync<object?>(
            operation,
            async token =>
            {
                await body(token).ConfigureAwait(false);
                return null;
            },
            ct).ConfigureAwait(false);
    }
}
