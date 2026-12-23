using System.Text.Json.Serialization;
using GhNvda.Contracts.Abstractions;
using GhNvda.Contracts.Formatting;
using GhNvda.Contracts.Localization;
using GhNvda.Contracts.Models;

namespace GhNvda.Services.Security;

/// <summary>
/// The three security alert lists through GitHub's REST endpoints. Each list pages by number and each
/// address below is quoted from GitHub's own page for it.
///
/// https://docs.github.com/en/rest/dependabot/alerts#list-dependabot-alerts-for-a-repository
///   GET /repos/{owner}/{repo}/dependabot/alerts?state=&amp;per_page=&amp;page=
///   number, state, dependency.package.name, dependency.manifest_path,
///   security_advisory.summary, security_advisory.severity, created_at, html_url
///
/// https://docs.github.com/en/rest/code-scanning/code-scanning#list-code-scanning-alerts-for-a-repository
///   GET /repos/{owner}/{repo}/code-scanning/alerts?state=&amp;per_page=&amp;page=
///   number, state, rule.id, rule.description, rule.severity, tool.name,
///   most_recent_instance.message.text, most_recent_instance.location.path and .start_line,
///   created_at, html_url
///
/// https://docs.github.com/en/rest/secret-scanning/secret-scanning#list-secret-scanning-alerts-for-a-repository
///   GET /repos/{owner}/{repo}/secret-scanning/alerts?state=&amp;per_page=&amp;page=
///   number, state, resolution, secret_type, secret_type_display_name, created_at, html_url
///
/// The secret itself is never read: the reply carries a <c>secret</c> member, and this service declares
/// no member for it, so no value can reach a screen, a log line or a spoken sentence.
/// </summary>
public sealed class GitHubSecurityService : ISecurityService
{
    /// <summary>The documented ceiling for these three endpoints: "per_page", maximum 100.</summary>
    private const int MaxPageSize = 100;

    private readonly IGitHubClient _client;

    /// <summary>Creates the service over the one API client.</summary>
    public GitHubSecurityService(IGitHubClient client)
    {
        _client = client;
    }

    /// <inheritdoc />
    public async Task<PagedResult<SecurityAlert>> GetAlertsAsync(
        string owner,
        string name,
        SecurityQuery query,
        CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(owner);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(query);

        var pageSize = Math.Clamp(query.Request.PageSize, 1, MaxPageSize);
        var page = PageNumber(query.Request.Cursor);

        var parameters = new Dictionary<string, string?>
        {
            // "open" is the documented value that narrows the list; leaving the parameter out asks for
            // every state, which is what the "all" choice means.
            ["state"] = query.State == SecurityStateFilter.Open ? "open" : null,
            ["per_page"] = NumberText.Format(pageSize),
            ["page"] = NumberText.Format(page),
        };

        var path = PathFor(owner, name, query.Kind);

        var items = query.Kind switch
        {
            SecurityAlertKind.Dependabot => await DependabotAsync(path, parameters, ct).ConfigureAwait(false),
            SecurityAlertKind.CodeScanning => await CodeScanningAsync(path, parameters, ct).ConfigureAwait(false),
            _ => await SecretScanningAsync(path, parameters, ct).ConfigureAwait(false),
        };

        var next = items.Count == pageSize ? NumberText.Format(page + 1) : null;

        return new PagedResult<SecurityAlert>(items, next, 0);
    }

    private async Task<List<SecurityAlert>> DependabotAsync(
        string path,
        IReadOnlyDictionary<string, string?> parameters,
        CancellationToken ct)
    {
        var rows = await _client.GetAsync<List<DependabotAlertPayload>>(path, parameters, ct).ConfigureAwait(false);
        var items = new List<SecurityAlert>();

        foreach (var row in rows ?? new List<DependabotAlertPayload>())
        {
            var package = row.Dependency?.Package;
            var detail = package is null
                ? string.Empty
                : string.Join(
                    Ar.Common.List.Separator + " ",
                    new[] { package.Name, package.Ecosystem, row.Dependency?.ManifestPath }
                        .Where(value => !string.IsNullOrWhiteSpace(value)));

            items.Add(new SecurityAlert(
                SecurityAlertKind.Dependabot,
                row.Number,
                row.SecurityAdvisory?.Summary ?? string.Empty,
                detail,
                row.SecurityAdvisory?.Severity ?? string.Empty,
                StateOf(row.State),
                row.CreatedAt,
                row.HtmlUrl ?? string.Empty));
        }

        return items;
    }

    private async Task<List<SecurityAlert>> CodeScanningAsync(
        string path,
        IReadOnlyDictionary<string, string?> parameters,
        CancellationToken ct)
    {
        var rows = await _client.GetAsync<List<CodeScanningAlertPayload>>(path, parameters, ct).ConfigureAwait(false);
        var items = new List<SecurityAlert>();

        foreach (var row in rows ?? new List<CodeScanningAlertPayload>())
        {
            var location = row.MostRecentInstance?.Location;
            var detail = string.Join(
                Ar.Common.List.Separator + " ",
                new[]
                {
                    row.Rule?.Id,
                    location?.Path,
                    location is null ? null : NumberText.Format(location.StartLine),
                    row.Tool?.Name,
                }.Where(value => !string.IsNullOrWhiteSpace(value)));

            items.Add(new SecurityAlert(
                SecurityAlertKind.CodeScanning,
                row.Number,
                row.Rule?.Description ?? row.Rule?.Id ?? string.Empty,
                detail,
                // Code scanning reports a rule severity and, when the rule carries one, a security
                // severity level; the security level is the one GitHub's own list shows first.
                string.IsNullOrWhiteSpace(row.Rule?.SecuritySeverityLevel) ? row.Rule?.Severity ?? string.Empty : row.Rule!.SecuritySeverityLevel!,
                StateOf(row.State),
                row.CreatedAt,
                row.HtmlUrl ?? string.Empty));
        }

        return items;
    }

    private async Task<List<SecurityAlert>> SecretScanningAsync(
        string path,
        IReadOnlyDictionary<string, string?> parameters,
        CancellationToken ct)
    {
        var rows = await _client.GetAsync<List<SecretScanningAlertPayload>>(path, parameters, ct).ConfigureAwait(false);
        var items = new List<SecurityAlert>();

        foreach (var row in rows ?? new List<SecretScanningAlertPayload>())
        {
            items.Add(new SecurityAlert(
                SecurityAlertKind.SecretScanning,
                row.Number,
                row.SecretTypeDisplayName ?? row.SecretType ?? string.Empty,
                row.SecretType ?? string.Empty,
                // Secret scanning reports no severity at all, so the field stays empty and the sentence
                // says it does rather than showing a word GitHub never sent.
                string.Empty,
                StateOf(row.State),
                row.CreatedAt,
                row.HtmlUrl ?? string.Empty));
        }

        return items;
    }

    /// <summary>The three documented list addresses, with each path segment escaped.</summary>
    private static string PathFor(string owner, string name, SecurityAlertKind kind)
    {
        var repository = "repos/" + Uri.EscapeDataString(owner) + "/" + Uri.EscapeDataString(name) + "/";

        return kind switch
        {
            SecurityAlertKind.Dependabot => repository + "dependabot/alerts",
            SecurityAlertKind.CodeScanning => repository + "code-scanning/alerts",
            _ => repository + "secret-scanning/alerts",
        };
    }

    /// <summary>
    /// The state as the app names it. The three endpoints use four words between them: open, dismissed,
    /// fixed, auto_dismissed and resolved. Anything else is unknown, never guessed.
    /// </summary>
    internal static SecurityAlertState StateOf(string? state) => state switch
    {
        "open" => SecurityAlertState.Open,
        "dismissed" => SecurityAlertState.Dismissed,
        "fixed" => SecurityAlertState.Fixed,
        "auto_dismissed" => SecurityAlertState.AutoDismissed,
        "resolved" => SecurityAlertState.Resolved,
        "closed" => SecurityAlertState.Closed,
        _ => SecurityAlertState.Unknown,
    };

    private static int PageNumber(string? cursor)
    {
        if (string.IsNullOrEmpty(cursor))
        {
            return 1;
        }

        return int.TryParse(cursor, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var page) && page > 0
            ? page
            : 1;
    }

    /// <summary>One Dependabot alert: the dependency, the advisory and the state.</summary>
    internal sealed class DependabotAlertPayload
    {
        [JsonPropertyName("number")]
        public int Number { get; set; }

        [JsonPropertyName("state")]
        public string? State { get; set; }

        [JsonPropertyName("created_at")]
        public DateTimeOffset CreatedAt { get; set; }

        [JsonPropertyName("html_url")]
        public string? HtmlUrl { get; set; }

        [JsonPropertyName("dependency")]
        public DependencyPayload? Dependency { get; set; }

        [JsonPropertyName("security_advisory")]
        public AdvisoryPayload? SecurityAdvisory { get; set; }
    }

    /// <summary>dependency: the package and the file that pulls it in.</summary>
    internal sealed class DependencyPayload
    {
        [JsonPropertyName("package")]
        public PackagePayload? Package { get; set; }

        [JsonPropertyName("manifest_path")]
        public string? ManifestPath { get; set; }
    }

    /// <summary>dependency.package: its name and its ecosystem.</summary>
    internal sealed class PackagePayload
    {
        [JsonPropertyName("name")]
        public string? Name { get; set; }

        [JsonPropertyName("ecosystem")]
        public string? Ecosystem { get; set; }
    }

    /// <summary>security_advisory: the summary and the severity, which are the two fields this screen shows.</summary>
    internal sealed class AdvisoryPayload
    {
        [JsonPropertyName("summary")]
        public string? Summary { get; set; }

        [JsonPropertyName("severity")]
        public string? Severity { get; set; }
    }

    /// <summary>One code scanning alert: the rule, the tool and the instance's location.</summary>
    internal sealed class CodeScanningAlertPayload
    {
        [JsonPropertyName("number")]
        public int Number { get; set; }

        [JsonPropertyName("state")]
        public string? State { get; set; }

        [JsonPropertyName("created_at")]
        public DateTimeOffset CreatedAt { get; set; }

        [JsonPropertyName("html_url")]
        public string? HtmlUrl { get; set; }

        [JsonPropertyName("rule")]
        public CodeScanningRulePayload? Rule { get; set; }

        [JsonPropertyName("tool")]
        public ToolPayload? Tool { get; set; }

        [JsonPropertyName("most_recent_instance")]
        public CodeScanningInstancePayload? MostRecentInstance { get; set; }
    }

    /// <summary>rule: its id, its description and its two severities.</summary>
    internal sealed class CodeScanningRulePayload
    {
        [JsonPropertyName("id")]
        public string? Id { get; set; }

        [JsonPropertyName("description")]
        public string? Description { get; set; }

        [JsonPropertyName("severity")]
        public string? Severity { get; set; }

        [JsonPropertyName("security_severity_level")]
        public string? SecuritySeverityLevel { get; set; }
    }

    /// <summary>tool: the scanner that reported the alert.</summary>
    internal sealed class ToolPayload
    {
        [JsonPropertyName("name")]
        public string? Name { get; set; }
    }

    /// <summary>most_recent_instance: where the alert was last seen.</summary>
    internal sealed class CodeScanningInstancePayload
    {
        [JsonPropertyName("message")]
        public CodeScanningMessagePayload? Message { get; set; }

        [JsonPropertyName("location")]
        public CodeScanningLocationPayload? Location { get; set; }
    }

    /// <summary>most_recent_instance.message: the sentence the scanner wrote.</summary>
    internal sealed class CodeScanningMessagePayload
    {
        [JsonPropertyName("text")]
        public string? Text { get; set; }
    }

    /// <summary>most_recent_instance.location: the file and the line.</summary>
    internal sealed class CodeScanningLocationPayload
    {
        [JsonPropertyName("path")]
        public string? Path { get; set; }

        [JsonPropertyName("start_line")]
        public int StartLine { get; set; }
    }

    /// <summary>
    /// One secret scanning alert. The reply also carries the secret itself, which this type deliberately
    /// does not declare: a value that is never read cannot be shown, logged or spoken.
    /// </summary>
    internal sealed class SecretScanningAlertPayload
    {
        [JsonPropertyName("number")]
        public int Number { get; set; }

        [JsonPropertyName("state")]
        public string? State { get; set; }

        [JsonPropertyName("resolution")]
        public string? Resolution { get; set; }

        [JsonPropertyName("secret_type")]
        public string? SecretType { get; set; }

        [JsonPropertyName("secret_type_display_name")]
        public string? SecretTypeDisplayName { get; set; }

        [JsonPropertyName("created_at")]
        public DateTimeOffset CreatedAt { get; set; }

        [JsonPropertyName("html_url")]
        public string? HtmlUrl { get; set; }
    }
}
