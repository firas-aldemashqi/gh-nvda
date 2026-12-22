using GhNvda.Contracts.Models;

namespace GhNvda.Contracts.Logging;

/// <summary>
/// The one logging entry point. Owned by WP0 and implemented by <c>FileLogStore</c>.
/// Implementations must never throw: a logging failure may not break the operation it describes,
/// and must never write a token, an authorization header, or a request body that contains one.
/// </summary>
public interface IAppLogger
{
    /// <summary>Records that an operation ran. The message key is an Arabic resource key, filled with the arguments.</summary>
    void Info(string operation, string? messageKey = null, params object?[] args);

    /// <summary>Records a recoverable problem.</summary>
    void Warning(string operation, string? messageKey = null, params object?[] args);

    /// <summary>Records a failure with the exception that caused it, redacted before it is stored.</summary>
    void Error(string operation, Exception exception, string? messageKey = null, params object?[] args);

    /// <summary>Records a failure that arrived already classified.</summary>
    void Error(string operation, GitHubError error, string? messageKey = null, params object?[] args);

    /// <summary>
    /// Raised after an entry is stored, on the thread that wrote it. The log screen subscribes so a
    /// new failure appears without polling. Handlers must not throw.
    /// </summary>
    event EventHandler<LogEntry>? EntryWritten;
}
