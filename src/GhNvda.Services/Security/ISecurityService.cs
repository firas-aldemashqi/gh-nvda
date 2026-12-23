using GhNvda.Contracts.Models;

namespace GhNvda.Services.Security;

/// <summary>Which of GitHub's three alert lists a row came from.</summary>
public enum SecurityAlertKind
{
    /// <summary>A vulnerable dependency Dependabot found.</summary>
    Dependabot,

    /// <summary>A code scanning result, such as CodeQL's.</summary>
    CodeScanning,

    /// <summary>A secret secret scanning found in the repository.</summary>
    SecretScanning,
}

/// <summary>The state of one alert, as the three endpoints write it. A value this app does not know is reported as unknown.</summary>
public enum SecurityAlertState
{
    /// <summary>Open and waiting.</summary>
    Open,

    /// <summary>Closed after a decision not to fix it.</summary>
    Dismissed,

    /// <summary>Dependabot closed it because the dependency was updated.</summary>
    Fixed,

    /// <summary>Dependabot dismissed it on its own, for example because the vulnerable range does not apply.</summary>
    AutoDismissed,

    /// <summary>Secret scanning closed it after the secret was dealt with.</summary>
    Resolved,

    /// <summary>Code scanning closed it.</summary>
    Closed,

    /// <summary>A value GitHub sent that this app does not name.</summary>
    Unknown,
}

/// <summary>Which alerts the list asks for: only the open ones, or every state.</summary>
public enum SecurityStateFilter
{
    /// <summary>Only the alerts that are open.</summary>
    Open,

    /// <summary>Every state, including the dismissed and the fixed ones.</summary>
    All,
}

/// <summary>
/// One alert, whichever list it came from. The three endpoints describe different things, so the fields
/// they share are carried here and the sentence that names the alert is built per kind:
/// <see cref="Title"/> is the advisory's summary, the scanning rule's description, or the secret type's
/// display name; <see cref="Detail"/> is the package and manifest, the file and line, or the secret type's
/// own id. <see cref="Severity"/> is whatever that endpoint reports and is empty where it reports none,
/// which is the case for secret scanning.
/// </summary>
public sealed record SecurityAlert(
    SecurityAlertKind Kind,
    int Number,
    string Title,
    string Detail,
    string Severity,
    SecurityAlertState State,
    DateTimeOffset CreatedAt,
    string HtmlUrl);

/// <summary>One page of one alert list: which kind, which states, and which page.</summary>
public sealed record SecurityQuery(SecurityAlertKind Kind, SecurityStateFilter State, PagedRequest Request)
{
    /// <summary>The first page of the open alerts of one kind.</summary>
    public static SecurityQuery FirstPage(SecurityAlertKind kind) => new(kind, SecurityStateFilter.Open, PagedRequest.First);
}

/// <summary>
/// The three security alert lists of one repository. It lives in the services layer, not in the frozen
/// contracts, for the same reason the issue and notification services do.
///
/// Every one of these endpoints needs the <c>security_events</c> scope, which the app already asks for,
/// and answers 403 or 404 when the repository does not have the feature enabled or the account cannot see
/// it. The screen reports that in Arabic as "not available here" rather than as an empty list, because an
/// empty list is a fact and a missing permission is a different one.
/// </summary>
public interface ISecurityService
{
    /// <summary>One page of one kind of alert, newest first.</summary>
    Task<PagedResult<SecurityAlert>> GetAlertsAsync(string owner, string name, SecurityQuery query, CancellationToken ct);
}
