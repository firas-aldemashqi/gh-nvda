using GhNvda.Contracts.Models;

namespace GhNvda.Contracts.Auth;

/// <summary>
/// One step of an OAuth device-flow sign-in, reported through IProgress so the screen can show and
/// announce it. The screen never invents any of these values; they all come from GitHub.
/// </summary>
public sealed record DeviceFlowState(
    DeviceFlowStateKind Kind,
    string? UserCode,
    string? VerificationUri,
    DateTimeOffset? ExpiresAt,
    int? PollIntervalSeconds,
    GitHubError? Error)
{
    /// <summary>The code is ready and the user must type it on the verification page.</summary>
    public static DeviceFlowState CodeReady(string userCode, string verificationUri, DateTimeOffset expiresAt, int pollIntervalSeconds) =>
        new(DeviceFlowStateKind.CodeReady, userCode, verificationUri, expiresAt, pollIntervalSeconds, null);

    /// <summary>GitHub has not been approved yet; the client is polling.</summary>
    public static DeviceFlowState Waiting(int pollIntervalSeconds) =>
        new(DeviceFlowStateKind.WaitingForUser, null, null, null, pollIntervalSeconds, null);

    /// <summary>GitHub asked the client to poll less often.</summary>
    public static DeviceFlowState SlowDown(int pollIntervalSeconds) =>
        new(DeviceFlowStateKind.SlowDown, null, null, null, pollIntervalSeconds, null);

    /// <summary>The code expired before the user approved it. The flow must start again.</summary>
    public static DeviceFlowState Expired() =>
        new(DeviceFlowStateKind.Expired, null, null, null, null, null);

    /// <summary>The sign-in finished; the token is stored.</summary>
    public static DeviceFlowState Completed() =>
        new(DeviceFlowStateKind.Completed, null, null, null, null, null);

    /// <summary>The sign-in failed for a classified reason.</summary>
    public static DeviceFlowState Failed(GitHubError error) =>
        new(DeviceFlowStateKind.Failed, null, null, null, null, error);
}

/// <summary>The steps a device-flow sign-in reports.</summary>
public enum DeviceFlowStateKind
{
    /// <summary>The request for a device code is in flight.</summary>
    Starting,

    /// <summary>A user code is ready to show.</summary>
    CodeReady,

    /// <summary>Waiting for the user to approve on the GitHub page.</summary>
    WaitingForUser,

    /// <summary>GitHub asked for a longer polling interval.</summary>
    SlowDown,

    /// <summary>The code expired.</summary>
    Expired,

    /// <summary>A token arrived and was stored.</summary>
    Completed,

    /// <summary>The flow failed.</summary>
    Failed,
}
