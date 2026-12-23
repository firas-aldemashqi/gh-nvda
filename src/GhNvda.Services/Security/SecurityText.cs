using GhNvda.Contracts.Formatting;
using GhNvda.Contracts.Localization;

namespace GhNvda.Services.Security;

/// <summary>
/// Every Arabic sentence the security screens show: the name of each alert list, the state and severity in
/// words, and the row a reader hears. The severities and states arrive from GitHub as fixed English words,
/// and the switches below are the one place they become Arabic; anything unrecognised says so instead of
/// putting an English word on an Arabic screen.
/// </summary>
public static class SecurityText
{
    /// <summary>The name of one alert list, as its tab and its heading read it.</summary>
    public static string KindName(SecurityAlertKind kind) => kind switch
    {
        SecurityAlertKind.Dependabot => Ar.Security.Kind.Dependabot,
        SecurityAlertKind.CodeScanning => Ar.Security.Kind.CodeScanning,
        _ => Ar.Security.Kind.SecretScanning,
    };

    /// <summary>The Arabic sentence for one alert state.</summary>
    public static string StateName(SecurityAlertState state) => state switch
    {
        SecurityAlertState.Open => Ar.Security.State.Open,
        SecurityAlertState.Dismissed => Ar.Security.State.Dismissed,
        SecurityAlertState.Fixed => Ar.Security.State.Fixed,
        SecurityAlertState.AutoDismissed => Ar.Security.State.AutoDismissed,
        SecurityAlertState.Resolved => Ar.Security.State.Resolved,
        SecurityAlertState.Closed => Ar.Security.State.Closed,
        _ => Ar.Common.Unknown,
    };

    /// <summary>
    /// The Arabic sentence for one severity. Secret scanning reports none, so an empty value says that
    /// GitHub did not report a severity instead of showing a word it never sent.
    /// </summary>
    public static string SeverityName(string? severity) => severity switch
    {
        "critical" => Ar.Security.Severity.Critical,
        "high" => Ar.Security.Severity.High,
        "medium" => Ar.Security.Severity.Medium,
        "low" => Ar.Security.Severity.Low,
        "warning" => Ar.Security.Severity.Warning,
        "note" => Ar.Security.Severity.Note,
        "error" => Ar.Security.Severity.Error,
        _ => Ar.Security.Severity.None,
    };

    /// <summary>The accessible name of one alert row: its kind, its number, what it is, how bad it is and its state.</summary>
    public static string DescribeRow(SecurityAlert alert)
    {
        ArgumentNullException.ThrowIfNull(alert);

        return Strings.Format(
            Ar.Security.Item.A11y,
            KindName(alert.Kind),
            Bidi.Isolate(NumberText.Format(alert.Number)),
            Bidi.Isolate(alert.Title),
            SeverityName(alert.Severity),
            StateName(alert.State));
    }

    /// <summary>
    /// The selected alert as labelled lines: what it is, where it is, how severe, its state and when it
    /// appeared, so a reader can step through them one at a time.
    /// </summary>
    public static IReadOnlyList<string> DetailLines(SecurityAlert alert)
    {
        ArgumentNullException.ThrowIfNull(alert);

        var lines = new List<string>
        {
            Strings.Format(Ar.Common.Label.Line, Ar.Security.Detail.Kind, KindName(alert.Kind)),
            Strings.Format(Ar.Common.Label.Line, Ar.Security.Detail.Number, Bidi.Isolate(NumberText.Format(alert.Number))),
            Strings.Format(Ar.Common.Label.Line, Ar.Security.Detail.Title, Bidi.Isolate(alert.Title)),
        };

        if (!string.IsNullOrWhiteSpace(alert.Detail))
        {
            lines.Add(Strings.Format(Ar.Common.Label.Line, Ar.Security.Detail.Where, Bidi.Isolate(alert.Detail)));
        }

        lines.Add(Strings.Format(Ar.Common.Label.Line, Ar.Security.Detail.Severity, SeverityName(alert.Severity)));
        lines.Add(Strings.Format(Ar.Common.Label.Line, Ar.Security.Detail.State, StateName(alert.State)));
        lines.Add(Strings.Format(Ar.Common.Label.Line, Ar.Security.Detail.Created, Bidi.Isolate(DateText.Format(alert.CreatedAt))));

        return lines;
    }

    /// <summary>The element id a screen restores focus to for one alert.</summary>
    public static string FocusId(SecurityAlertKind kind, int number) =>
        "alert:" + KindToken(kind) + ":" + NumberText.Format(number);

    /// <summary>A stable, Latin token for one kind, used only inside an element id.</summary>
    public static string KindToken(SecurityAlertKind kind) => kind switch
    {
        SecurityAlertKind.Dependabot => "dependabot",
        SecurityAlertKind.CodeScanning => "code",
        _ => "secret",
    };

    /// <summary>How many alerts of one kind were loaded, said as one sentence.</summary>
    public static string Loaded(SecurityAlertKind kind, int count) =>
        Strings.Format(Ar.Security.List.Loaded, KindName(kind), NumberText.Format(count));
}
