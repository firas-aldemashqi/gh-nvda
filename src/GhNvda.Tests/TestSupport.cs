using System.Net;
using System.Text;
using GhNvda.Contracts.Abstractions;
using GhNvda.Contracts.Logging;
using GhNvda.Contracts.Models;
using GhNvda.Services.Api;

namespace GhNvda.Tests;

/// <summary>
/// The stub the whole API and sign-in test suite runs against: a queue of canned replies and a record
/// of what was actually asked. No test in this project touches the network, so a green run proves the
/// code, not the connection.
/// </summary>
internal sealed class StubHttpMessageHandler : HttpMessageHandler
{
    private readonly Queue<Func<HttpResponseMessage>> _replies = new();

    /// <summary>Every request that reached the handler, in order.</summary>
    public List<StubRequest> Requests { get; } = new();

    /// <summary>Queues one JSON reply with optional headers.</summary>
    public StubHttpMessageHandler Reply(HttpStatusCode status, string body = "", params (string Name, string Value)[] headers)
    {
        _replies.Enqueue(() =>
        {
            var response = new HttpResponseMessage(status);

            if (body.Length > 0)
            {
                response.Content = new StringContent(body, Encoding.UTF8, "application/json");
            }

            foreach (var (name, value) in headers)
            {
                if (!response.Headers.TryAddWithoutValidation(name, value))
                {
                    response.Content?.Headers.TryAddWithoutValidation(name, value);
                }
            }

            return response;
        });

        return this;
    }

    /// <summary>Queues one reply whose body is bytes, for an archive a string cannot carry.</summary>
    public StubHttpMessageHandler ReplyBytes(HttpStatusCode status, byte[] body, long? contentLength = null)
    {
        _replies.Enqueue(() =>
        {
            var response = new HttpResponseMessage(status)
            {
                Content = new ByteArrayContent(body),
            };

            if (contentLength is { } length)
            {
                response.Content.Headers.ContentLength = length;
            }

            return response;
        });

        return this;
    }

    /// <summary>Queues a reply that is never produced, because the transport failed instead.</summary>
    public StubHttpMessageHandler FailWith(Exception exception)
    {
        _replies.Enqueue(() => throw exception);
        return this;
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        var body = request.Content is null ? null : await request.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
        Requests.Add(StubRequest.From(request, body));

        if (_replies.Count == 0)
        {
            throw new InvalidOperationException("No reply was queued for " + request.Method + " " + request.RequestUri);
        }

        return _replies.Dequeue()();
    }
}

/// <summary>One captured request, with the headers copied out so it can be read after disposal.</summary>
internal sealed class StubRequest
{
    private readonly Dictionary<string, string> _headers = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> _form = new(StringComparer.Ordinal);

    public required HttpMethod Method { get; init; }

    public required Uri Uri { get; init; }

    public string? Body { get; init; }

    /// <summary>One request header, or null when it was not sent.</summary>
    public string? Header(string name) => _headers.TryGetValue(name, out var value) ? value : null;

    /// <summary>One form field of an application/x-www-form-urlencoded body, or null.</summary>
    public string? Form(string name) => _form.TryGetValue(name, out var value) ? value : null;

    public static StubRequest From(HttpRequestMessage request, string? body)
    {
        var captured = new StubRequest
        {
            Method = request.Method,
            Uri = request.RequestUri!,
            Body = body,
        };

        foreach (var header in request.Headers)
        {
            captured._headers[header.Key] = string.Join(",", header.Value);
        }

        if (body is { Length: > 0 } && request.Content?.Headers.ContentType?.MediaType == "application/x-www-form-urlencoded")
        {
            foreach (var pair in body.Split('&', StringSplitOptions.RemoveEmptyEntries))
            {
                var parts = pair.Split('=', 2);
                // A form body writes a space as '+', so it is turned back into one before decoding.
                captured._form[Decode(parts[0])] = parts.Length > 1 ? Decode(parts[1]) : string.Empty;
            }
        }

        return captured;
    }

    private static string Decode(string value) => Uri.UnescapeDataString(value.Replace("+", " ", StringComparison.Ordinal));
}

/// <summary>A token store that keeps tokens in memory and remembers what happened to them.</summary>
internal sealed class FakeTokenStore : ITokenStore
{
    private readonly Dictionary<string, StoredToken> _tokens = new(StringComparer.Ordinal);

    public int SaveCount { get; private set; }

    public int DeleteCount { get; private set; }

    public StoredToken? this[string accountId] => _tokens.TryGetValue(accountId, out var token) ? token : null;

    public Task<StoredToken?> LoadAsync(string accountId) =>
        Task.FromResult(this[accountId]);

    public Task SaveAsync(StoredToken token)
    {
        _tokens[token.AccountId] = token;
        SaveCount++;
        return Task.CompletedTask;
    }

    public Task DeleteAsync(string accountId)
    {
        _tokens.Remove(accountId);
        DeleteCount++;
        return Task.CompletedTask;
    }
}

/// <summary>Settings that hold every value in memory, including the ones the settings screen writes.</summary>
internal sealed class FakeSettings : IAppSettings
{
    public string? LastAccountLogin { get; set; }

    public string? StartSection { get; set; }

    public bool WindowsNotifications { get; set; } = true;

    public bool AnnounceProgress { get; set; } = true;

    public int LogRetentionDays { get; set; } = 7;

    public bool LastSaveFailed { get; set; }

    public int SaveCount { get; private set; }

    public Task LoadAsync(CancellationToken ct) => Task.CompletedTask;

    public Task SaveAsync(CancellationToken ct)
    {
        SaveCount++;
        return Task.CompletedTask;
    }

    public Task SetStartSectionAsync(string? screenId, CancellationToken ct)
    {
        StartSection = screenId;
        return SaveAsync(ct);
    }

    public Task SetWindowsNotificationsAsync(bool enabled, CancellationToken ct)
    {
        WindowsNotifications = enabled;
        return SaveAsync(ct);
    }

    public Task SetAnnounceProgressAsync(bool enabled, CancellationToken ct)
    {
        AnnounceProgress = enabled;
        return SaveAsync(ct);
    }

    public Task SetLogRetentionDaysAsync(int days, CancellationToken ct)
    {
        LogRetentionDays = days;
        return SaveAsync(ct);
    }

    public Task SetLastAccountAsync(string? login, CancellationToken ct)
    {
        LastAccountLogin = login;
        return Task.CompletedTask;
    }
}

/// <summary>A logger that keeps every line it was given, so a test can prove what is not in the log.</summary>
internal sealed class FakeLogger : IAppLogger
{
    public List<string> Entries { get; } = new();

    public event EventHandler<LogEntry>? EntryWritten;

    public void Info(string operation, string? messageKey = null, params object?[] args) =>
        Record("info", operation, messageKey, null, args);

    public void Warning(string operation, string? messageKey = null, params object?[] args) =>
        Record("warning", operation, messageKey, null, args);

    public void Error(string operation, Exception exception, string? messageKey = null, params object?[] args) =>
        Record("error", operation, messageKey, exception.Message, args);

    public void Error(string operation, GitHubError error, string? messageKey = null, params object?[] args) =>
        Record("error", operation, messageKey, error.Detail, args);

    public string AllText => string.Join("\n", Entries);

    private void Record(string level, string operation, string? messageKey, string? detail, object?[] args)
    {
        Entries.Add(level + " " + operation + " " + messageKey + " " + string.Join(",", args) + " " + detail);

        EntryWritten?.Invoke(
            this,
            new LogEntry(Entries.Count, DateTimeOffset.UtcNow, LogLevel.Info, operation, messageKey, Array.Empty<string>(), detail, null));
    }
}

/// <summary>Runs the body and records the failure, exactly like the real runner, without a file.</summary>
internal sealed class FakeRunner : IOperationRunner
{
    private readonly FakeLogger _logger;

    public FakeRunner(FakeLogger logger)
    {
        _logger = logger;
    }

    public async Task<T> RunAsync<T>(string operation, Func<CancellationToken, Task<T>> body, CancellationToken ct)
    {
        try
        {
            return await body(ct).ConfigureAwait(false);
        }
        catch (GitHubException failure)
        {
            _logger.Error(operation, failure.Error);
            throw;
        }
        catch (OperationCanceledException)
        {
            _logger.Warning(operation, "cancelled");
            throw;
        }
    }

    public async Task RunAsync(string operation, Func<CancellationToken, Task> body, CancellationToken ct) =>
        await RunAsync<object?>(operation, async token => { await body(token).ConfigureAwait(false); return null; }, ct).ConfigureAwait(false);
}

/// <summary>A clock a test can move, so an expiry is reached without waiting for one.</summary>
internal sealed class MutableClock
{
    public MutableClock(DateTimeOffset? start = null)
    {
        Now = start ?? new DateTimeOffset(2026, 12, 22, 12, 0, 0, TimeSpan.Zero);
    }

    public DateTimeOffset Now { get; set; }

    public DateTimeOffset Read() => Now;

    public void Advance(TimeSpan by) => Now += by;
}

/// <summary>Records every wait a service asks for and never actually waits.</summary>
internal sealed class RecordingDelay
{
    private readonly MutableClock _clock;
    private readonly bool _advanceClock;

    public RecordingDelay(MutableClock clock, bool advanceClock = true)
    {
        _clock = clock;
        _advanceClock = advanceClock;
    }

    public List<TimeSpan> Waits { get; } = new();

    public Task Delay(TimeSpan wait, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        Waits.Add(wait);

        if (_advanceClock)
        {
            _clock.Advance(wait);
        }

        return Task.CompletedTask;
    }
}

/// <summary>Collects the progress a sign-in reports, in order.</summary>
internal sealed class RecordingProgress<T> : IProgress<T>
{
    public List<T> Reported { get; } = new();

    public void Report(T value) => Reported.Add(value);
}

/// <summary>Hands the API client a fixed token.</summary>
internal sealed class StubTokenProvider : IAccessTokenProvider
{
    private readonly string? _token;

    public StubTokenProvider(string? token = "gho_stub_token")
    {
        _token = token;
    }

    public int Calls { get; private set; }

    public Task<string> GetTokenAsync(CancellationToken ct)
    {
        Calls++;

        return _token is null
            ? throw new GitHubException(GitHubError.Create(GitHubErrorKind.Auth, "test", "nobody is signed in"))
            : Task.FromResult(_token);
    }
}

/// <summary>A folder under the temp directory that is deleted when the test ends.</summary>
internal sealed class TempFolder : IDisposable
{
    public TempFolder()
    {
        Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "ghnvda-tests-" + Guid.NewGuid().ToString("n"));
        Directory.CreateDirectory(Path);
    }

    public string Path { get; }

    public void Dispose()
    {
        try
        {
            Directory.Delete(Path, recursive: true);
        }
        catch (IOException)
        {
            // A leftover temp folder is not worth failing a test over.
        }
    }
}
