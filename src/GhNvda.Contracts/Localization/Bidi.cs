using System.Text;

namespace GhNvda.Contracts.Localization;

/// <summary>
/// The one place that knows the direction this app is laid out in, and the only place that inserts
/// Unicode bidi control characters.
///
/// Why this exists: WPF takes the paragraph base direction of every text run from the element's
/// <c>FlowDirection</c>. With a left-to-right base, the bidi algorithm still draws an Arabic run
/// right-to-left on its own, but it orders the runs of a mixed sentence left-to-right, so an Arabic
/// sentence carrying a repository name, a branch, a hash or a date reads with its parts in the wrong
/// order. The base direction is therefore not a style choice: it is what makes the sentence readable.
///
/// The other half is the boundary between an Arabic sentence and a Latin identifier. Neutral
/// characters (a slash, a dash, a bracket, a full stop) take their side from their surroundings, so
/// "owner/name" at the end of an Arabic sentence can put the slash or a trailing comma on the wrong
/// end. <see cref="Isolate"/> wraps such a value in a Unicode isolate (U+2066 LEFT-TO-RIGHT ISOLATE,
/// U+2069 POP DIRECTIONAL ISOLATE), which pins the value's own order and keeps the Arabic around it
/// untouched. Screen readers ignore the two characters, and the catalog holds no bidi characters of
/// its own (a test proves that).
/// </summary>
public static class Bidi
{
    /// <summary>The value of <c>FlowDirection</c> every window and every screen root must carry.</summary>
    public const string FlowDirection = "RightToLeft";

    /// <summary>The UI language, as the XAML <c>Language</c> attribute and the thread culture both take it.</summary>
    public const string UiLanguage = "ar-SY";

    /// <summary>U+2066 LEFT-TO-RIGHT ISOLATE: starts a run whose internal order is fixed.</summary>
    public const char LeftToRightIsolate = '\u2066';

    /// <summary>U+2069 POP DIRECTIONAL ISOLATE: ends the innermost isolate.</summary>
    public const char PopDirectionalIsolate = '\u2069';

    /// <summary>
    /// Wraps a value that must keep its own left-to-right order inside an Arabic sentence: a
    /// repository name, a branch, a commit hash, a path, a login, a code fragment.
    /// Null, empty and blank values come back unchanged, so a missing value never leaves a stray
    /// control character in the sentence.
    /// </summary>
    public static string Isolate(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }

        return LeftToRightIsolate + value + PopDirectionalIsolate;
    }

    /// <summary>
    /// Wraps a value that already carries its own direction, such as a number or a formatted date, so
    /// the sentence around it cannot reorder its parts. Numbers are Latin digits by design.
    /// </summary>
    public static string IsolateNumber(string? value) => Isolate(value);

    /// <summary>True when the text already holds a bidi control character, so callers can avoid nesting.</summary>
    public static bool HasControls(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return false;
        }

        foreach (var character in value)
        {
            if (IsControl(character))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Removes every bidi control character. Used by the tests that prove the catalog is plain text.</summary>
    public static string Strip(string value)
    {
        ArgumentNullException.ThrowIfNull(value);

        var builder = new StringBuilder(value.Length);

        foreach (var character in value)
        {
            if (!IsControl(character))
            {
                builder.Append(character);
            }
        }

        return builder.ToString();
    }

    /// <summary>The bidi control characters this app may insert, and nothing else.</summary>
    private static bool IsControl(char character) =>
        character is LeftToRightIsolate or PopDirectionalIsolate or '\u200E' or '\u200F' or '\u202A' or '\u202B' or '\u202C';
}
