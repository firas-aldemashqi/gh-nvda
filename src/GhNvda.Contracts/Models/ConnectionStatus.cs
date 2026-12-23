namespace GhNvda.Contracts.Models;

/// <summary>What the last exchange with GitHub actually did.</summary>
public enum ConnectionState
{
    /// <summary>Nothing has been asked this session, so nothing is known.</summary>
    Unknown,

    /// <summary>The last exchange got an answer from GitHub, whatever that answer said.</summary>
    Online,

    /// <summary>The last exchange never reached GitHub.</summary>
    Offline,
}

/// <summary>
/// The connection as the status bar reports it: which of the three states it is, when the last answer
/// arrived, and the kind of the failure that made it offline. Facts about the last exchange, never a guess
/// and never a constant.
/// </summary>
public sealed record ConnectionStatus(ConnectionState State, DateTimeOffset? LastAnswerAt, GitHubErrorKind? LastFailure)
{
    /// <summary>Before the first exchange of the session.</summary>
    public static ConnectionStatus Unknown { get; } = new(ConnectionState.Unknown, null, null);

    /// <summary>GitHub answered at <paramref name="at"/>.</summary>
    public static ConnectionStatus Online(DateTimeOffset at) => new(ConnectionState.Online, at, null);

    /// <summary>The last exchange never reached GitHub; the last answer, if any, is kept.</summary>
    public static ConnectionStatus Offline(DateTimeOffset? lastAnswerAt, GitHubErrorKind kind) =>
        new(ConnectionState.Offline, lastAnswerAt, kind);
}
