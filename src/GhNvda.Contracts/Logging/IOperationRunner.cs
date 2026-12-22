namespace GhNvda.Contracts.Logging;

/// <summary>
/// The recommended way to run anything that can fail. Wraps the work in a log entry on start and on
/// finish, records the failure with its details, and rethrows so the caller can still show a dialog.
/// A screen, a service and a background refresh all go through this, so nothing disappears silently.
/// </summary>
public interface IOperationRunner
{
    /// <summary>Runs the body, logging start, success and failure under the operation id.</summary>
    Task<T> RunAsync<T>(string operation, Func<CancellationToken, Task<T>> body, CancellationToken ct);

    /// <summary>Runs the body with no return value, logging the same way.</summary>
    Task RunAsync(string operation, Func<CancellationToken, Task> body, CancellationToken ct);
}
