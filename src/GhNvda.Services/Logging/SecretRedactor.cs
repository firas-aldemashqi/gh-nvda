using System.Text.RegularExpressions;

namespace GhNvda.Services.Logging;

/// <summary>
/// Removes anything that looks like a credential before text is written to the log or copied to the
/// clipboard. The log is a plain file on disk that the user may paste anywhere, so it must never hold a
/// token, an authorization header, or a client secret. The automated test suite proves this on
/// representative strings.
/// </summary>
public static partial class SecretRedactor
{
    private const string Replacement = "[redacted]";

    /// <summary>The longest text the log keeps. Anything longer is cut, so one huge exception cannot fill the disk.</summary>
    public const int MaxLength = 8000;

    /// <summary>Returns the text with every credential-shaped run replaced, and length-capped.</summary>
    public static string Redact(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return string.Empty;
        }

        var result = text;
        result = TokenPattern().Replace(result, Replacement);
        result = FineGrainedPattern().Replace(result, Replacement);
        result = BearerPattern().Replace(result, "Bearer " + Replacement);
        result = AssignmentPattern().Replace(result, "$1=" + Replacement);

        if (result.Length > MaxLength)
        {
            result = result.Substring(0, MaxLength) + "...";
        }

        return result;
    }

    // GitHub token shapes: gho_, ghu_, ghs_, ghr_, ghp_ followed by the token body.
    [GeneratedRegex(@"\bgh[pousr]_[A-Za-z0-9]{16,}\b", RegexOptions.CultureInvariant)]
    private static partial Regex TokenPattern();

    // Fine-grained tokens: github_pat_...
    [GeneratedRegex(@"\bgithub_pat_[A-Za-z0-9_]{16,}\b", RegexOptions.CultureInvariant)]
    private static partial Regex FineGrainedPattern();

    // An Authorization header value written inline.
    [GeneratedRegex(@"(?i)\bbearer\s+[A-Za-z0-9._\-]{8,}", RegexOptions.CultureInvariant)]
    private static partial Regex BearerPattern();

    // key=value and key: value pairs whose key names a credential.
    [GeneratedRegex(
        @"(?i)\b(token|access_token|refresh_token|client_secret|password|authorization|api_key)\b\s*[:=]\s*[^\s,;""']+",
        RegexOptions.CultureInvariant)]
    private static partial Regex AssignmentPattern();
}
