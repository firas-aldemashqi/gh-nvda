namespace GhNvda.Contracts.Logging;

/// <summary>
/// Reads the log the app has written, for the in-app log screen. Owned by WP0.
/// Reading is newest-first and bounded by the query, so the screen never loads a whole week of entries.
/// </summary>
public interface IErrorLogReader
{
    /// <summary>The folder the log files live in, shown in the log screen so the user can find them.</summary>
    string LogDirectory { get; }

    /// <summary>The entries matching the query, newest first.</summary>
    Task<IReadOnlyList<LogEntry>> ReadAsync(LogQuery query, CancellationToken ct);

    /// <summary>Deletes every log file. The caller confirms with the user first.</summary>
    Task ClearAsync(CancellationToken ct);
}
