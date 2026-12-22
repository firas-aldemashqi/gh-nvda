namespace GhNvda.Contracts.Logging;

/// <summary>
/// One recorded event. Every operation the app performs writes at least one of these, and every
/// failure writes one with the time, what was attempted and the details.
/// The in-app log reader shows them; nothing else in the app is allowed to swallow a failure.
/// </summary>
public sealed record LogEntry(
    long Sequence,
    DateTimeOffset TimestampUtc,
    LogLevel Level,
    string Operation,
    string? MessageKey,
    IReadOnlyList<string> MessageArguments,
    string? Detail,
    string? AccountLogin);

/// <summary>How serious a recorded event is. There are only three, because the reader filters on them.</summary>
public enum LogLevel
{
    /// <summary>An operation ran and finished.</summary>
    Info,

    /// <summary>Something recoverable: a fallback was used, a request was retried, data was stale.</summary>
    Warning,

    /// <summary>An operation failed. The user either saw a dialog or will see this entry.</summary>
    Error,
}

/// <summary>
/// What the in-app reader asks for. All fields are optional; the defaults show the newest entries.
/// </summary>
public sealed record LogQuery(
    LogLevel? MinimumLevel = null,
    string? OperationPrefix = null,
    DateTimeOffset? Since = null,
    int MaxEntries = 500);
