using GhNvda.Contracts.Localization;

namespace GhNvda.Services.Security;

/// <summary>
/// The operation id the security screens log under. The value is what the log file stores, so it never
/// changes once shipped; the Arabic name is in the catalog under the matching Log.Operation key.
/// </summary>
public static class SecurityOperations
{
    /// <summary>Loading one kind of security alert for a repository.</summary>
    public const string Alerts = LogOperations.SecurityAlerts;
}
