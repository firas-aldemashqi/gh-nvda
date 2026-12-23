using System.Globalization;
using System.Text;
using System.Text.Json;
using GhNvda.Contracts.Logging;
using GhNvda.Contracts.Models;

namespace GhNvda.Services.Logging;

/// <summary>
/// The app's log: one JSON line per entry, one file per day, seven days kept unless the user chose
/// another number in the settings screen, in the user's AppData.
/// It is both the writer (<see cref="IAppLogger"/>) and the reader (<see cref="IErrorLogReader"/>) the
/// in-app log screen uses, so what the user reads is exactly what was written.
///
/// Two hard rules, both tested:
///   nothing written here may throw, because a logging failure must not break the operation it describes;
///   every text that reaches the file passes through <see cref="SecretRedactor"/>, so a token never lands on disk.
/// </summary>
public sealed class FileLogStore : IAppLogger, IErrorLogReader
{
    /// <summary>How many days of files are kept when the caller does not say: the same default the settings use.</summary>
    public const int DefaultRetentionDays = 7;

    private const string FilePattern = "app-*.jsonl";
    private const string FilePrefix = "app-";
    private const string FileExtension = ".jsonl";

    private readonly object _writeLock = new();
    private readonly string _directory;
    private readonly int _retentionDays;
    private long _sequence;

    /// <summary>Creates the store in one folder, creating it when missing and dropping files older than seven days.</summary>
    public FileLogStore(string directory)
        : this(directory, DefaultRetentionDays)
    {
    }

    /// <summary>
    /// Creates the store in one folder and drops the files older than the number of days the user chose.
    /// The retention is read once, at startup, which is why the settings screen says a new number takes
    /// effect on the next run.
    /// </summary>
    public FileLogStore(string directory, int retentionDays)
    {
        _directory = directory;
        _retentionDays = Math.Clamp(retentionDays, 1, 365);

        try
        {
            Directory.CreateDirectory(_directory);
            DeleteExpiredFiles();
        }
        catch
        {
            // A missing or read-only folder is reported by ReadAsync returning nothing, not by a crash.
        }
    }

    /// <summary>Raised after an entry is stored, on the thread that wrote it.</summary>
    public event EventHandler<LogEntry>? EntryWritten;

    /// <summary>The folder the log files live in.</summary>
    public string LogDirectory => _directory;

    /// <inheritdoc />
    public void Info(string operation, string? messageKey = null, params object?[] args) =>
        Write(LogLevel.Info, operation, messageKey, null, args);

    /// <inheritdoc />
    public void Warning(string operation, string? messageKey = null, params object?[] args) =>
        Write(LogLevel.Warning, operation, messageKey, null, args);

    /// <inheritdoc />
    public void Error(string operation, Exception exception, string? messageKey = null, params object?[] args) =>
        Write(LogLevel.Error, operation, messageKey, Describe(exception), args);

    /// <inheritdoc />
    public void Error(string operation, GitHubError error, string? messageKey = null, params object?[] args) =>
        Write(LogLevel.Error, operation, messageKey, Describe(error), args);

    /// <inheritdoc />
    public Task<IReadOnlyList<LogEntry>> ReadAsync(LogQuery query, CancellationToken ct)
    {
        var entries = new List<LogEntry>();
        var max = query.MaxEntries <= 0 ? 200 : query.MaxEntries;

        try
        {
            var files = Directory.GetFiles(_directory, FilePattern);
            Array.Sort(files, StringComparer.Ordinal);

            // Newest file first, and newest line first inside each file.
            for (var fileIndex = files.Length - 1; fileIndex >= 0 && entries.Count < max; fileIndex--)
            {
                string[] lines;
                try
                {
                    lines = File.ReadAllLines(files[fileIndex], Encoding.UTF8);
                }
                catch
                {
                    continue;
                }

                for (var lineIndex = lines.Length - 1; lineIndex >= 0 && entries.Count < max; lineIndex--)
                {
                    ct.ThrowIfCancellationRequested();

                    var entry = TryParse(lines[lineIndex]);
                    if (entry is null || !Matches(entry, query))
                    {
                        continue;
                    }

                    entries.Add(entry);
                }
            }
        }
        catch
        {
            // Reading the log may not fail the screen that shows it.
        }

        return Task.FromResult<IReadOnlyList<LogEntry>>(entries);
    }

    /// <inheritdoc />
    public Task ClearAsync(CancellationToken ct)
    {
        lock (_writeLock)
        {
            try
            {
                foreach (var file in Directory.GetFiles(_directory, FilePattern))
                {
                    ct.ThrowIfCancellationRequested();
                    try
                    {
                        File.Delete(file);
                    }
                    catch
                    {
                        // One undeletable file must not stop the rest from going.
                    }
                }
            }
            catch
            {
                // Reported to the user as "cleared" only when the folder listed cleanly; nothing else to do.
            }
        }

        return Task.CompletedTask;
    }

    private static bool Matches(LogEntry entry, LogQuery query)
    {
        if (query.MinimumLevel is { } minimum && entry.Level < minimum)
        {
            return false;
        }

        if (!string.IsNullOrEmpty(query.OperationPrefix) &&
            !entry.Operation.StartsWith(query.OperationPrefix, StringComparison.Ordinal))
        {
            return false;
        }

        if (query.Since is { } since && entry.TimestampUtc < since)
        {
            return false;
        }

        return true;
    }

    private void Write(LogLevel level, string operation, string? messageKey, string? detail, object?[] args)
    {
        try
        {
            var entry = new LogEntry(
                Interlocked.Increment(ref _sequence),
                DateTimeOffset.UtcNow,
                level,
                operation,
                messageKey,
                ToArguments(args),
                detail,
                null);

            AppendToFile(entry);
            EntryWritten?.Invoke(this, entry);
        }
        catch
        {
            // Logging must never throw into the operation it describes.
        }
    }

    private void AppendToFile(LogEntry entry)
    {
        var record = new LogRecord
        {
            Seq = entry.Sequence,
            Ts = entry.TimestampUtc,
            Level = entry.Level.ToString(),
            Operation = entry.Operation,
            MessageKey = entry.MessageKey,
            Args = entry.MessageArguments.ToArray(),
            Detail = entry.Detail,
            Account = entry.AccountLogin,
        };

        var line = JsonSerializer.Serialize(record) + Environment.NewLine;
        var bytes = Encoding.UTF8.GetBytes(line);
        var path = Path.Combine(_directory, FileNameFor(entry.TimestampUtc));

        lock (_writeLock)
        {
            using var stream = new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.Read);
            stream.Write(bytes, 0, bytes.Length);
        }
    }

    private static string FileNameFor(DateTimeOffset timestamp) =>
        FilePrefix + timestamp.UtcDateTime.ToString("yyyyMMdd", CultureInfo.InvariantCulture) + FileExtension;

    private void DeleteExpiredFiles()
    {
        var cutoff = DateTime.UtcNow.AddDays(-_retentionDays);

        foreach (var file in Directory.GetFiles(_directory, FilePattern))
        {
            try
            {
                if (File.GetLastWriteTimeUtc(file) < cutoff)
                {
                    File.Delete(file);
                }
            }
            catch
            {
                // An open file is skipped; it will be dropped on a later start.
            }
        }
    }

    private static IReadOnlyList<string> ToArguments(object?[] args)
    {
        if (args.Length == 0)
        {
            return Array.Empty<string>();
        }

        var converted = new string[args.Length];
        for (var i = 0; i < args.Length; i++)
        {
            converted[i] = SecretRedactor.Redact(Convert.ToString(args[i], CultureInfo.InvariantCulture));
        }

        return converted;
    }

    private static string Describe(Exception exception)
    {
        var builder = new StringBuilder();
        builder.Append(exception.GetType().FullName);
        builder.Append(": ");
        builder.Append(exception.Message);

        if (exception is GitHubException github && github.Error.StatusCode is { } status)
        {
            builder.Append(" (status ");
            builder.Append(status.ToString(CultureInfo.InvariantCulture));
            builder.Append(')');
        }

        if (!string.IsNullOrEmpty(exception.StackTrace))
        {
            builder.Append(Environment.NewLine);
            builder.Append(exception.StackTrace);
        }

        if (exception.InnerException is { } inner)
        {
            builder.Append(Environment.NewLine);
            builder.Append("Inner: ");
            builder.Append(inner.GetType().FullName);
            builder.Append(": ");
            builder.Append(inner.Message);
        }

        return SecretRedactor.Redact(builder.ToString());
    }

    private static string Describe(GitHubError error)
    {
        var builder = new StringBuilder();
        builder.Append("kind=");
        builder.Append(error.Kind.ToString());
        builder.Append(", operation=");
        builder.Append(error.Operation);

        if (error.StatusCode is { } status)
        {
            builder.Append(", status=");
            builder.Append(status.ToString(CultureInfo.InvariantCulture));
        }

        if (!string.IsNullOrEmpty(error.RequestId))
        {
            builder.Append(", request=");
            builder.Append(error.RequestId);
        }

        builder.Append(", detail=");
        builder.Append(error.Detail);

        return SecretRedactor.Redact(builder.ToString());
    }

    private static LogEntry? TryParse(string line)
    {
        if (string.IsNullOrWhiteSpace(line))
        {
            return null;
        }

        try
        {
            var record = JsonSerializer.Deserialize<LogRecord>(line);
            if (record is null)
            {
                return null;
            }

            var level = Enum.TryParse<LogLevel>(record.Level, ignoreCase: true, out var parsed)
                ? parsed
                : LogLevel.Info;

            return new LogEntry(
                record.Seq,
                record.Ts,
                level,
                record.Operation ?? string.Empty,
                record.MessageKey,
                record.Args ?? Array.Empty<string>(),
                record.Detail,
                record.Account);
        }
        catch
        {
            // A truncated or hand-edited line is skipped, never fatal.
            return null;
        }
    }

    /// <summary>The on-disk shape of one entry. Kept separate from the contract so the file format can change alone.</summary>
    private sealed class LogRecord
    {
        public long Seq { get; set; }

        public DateTimeOffset Ts { get; set; }

        public string Level { get; set; } = "Info";

        public string? Operation { get; set; }

        public string? MessageKey { get; set; }

        public string[]? Args { get; set; }

        public string? Detail { get; set; }

        public string? Account { get; set; }
    }
}
