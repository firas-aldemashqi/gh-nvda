using System.Globalization;

namespace GhNvda.Contracts.Localization;

/// <summary>
/// Thrown when code asks for a key that the Arabic catalog does not define.
/// There is no English fallback and no key-name fallback: an unknown key is a bug, not a state.
/// </summary>
public sealed class MissingStringException(string key)
    : Exception($"Arabic string key '{key}' is missing from Resources/strings.ar.json.")
{
    /// <summary>The key that was not found.</summary>
    public string Key { get; } = key;
}

/// <summary>
/// The one way the app turns a catalog key into text. Keys are the consts on <see cref="Ar"/>, so a
/// key that is not in the catalog does not compile; this class covers the rest of the path and throws
/// rather than showing an English string or a key name.
/// </summary>
public static class Strings
{
    /// <summary>Returns the Arabic string for a catalog key.</summary>
    public static string Get(string key) =>
        ArKeys.Map.TryGetValue(key, out var value) ? value : throw new MissingStringException(key);

    /// <summary>
    /// Formats a catalog string with its numbered placeholders. Numbers are formatted with
    /// <see cref="ArabicFormat.Culture"/>, which is ar-SY with Latin digits, so nothing here can
    /// produce Arabic-Indic digits.
    /// </summary>
    public static string Format(string template, params object?[] arguments) =>
        string.Format(ArabicFormat.Culture, template, arguments);

    /// <summary>
    /// Formats a catalog entry by key, for places that store a key rather than the text, such as a log
    /// entry written last week. Throws when the key is gone.
    /// </summary>
    public static string FormatKey(string key, params object?[] arguments) =>
        string.Format(ArabicFormat.Culture, Get(key), arguments);
}

/// <summary>
/// Arabic formatting with Latin digits. ar-SY would otherwise shape numbers with Arabic-Indic digits,
/// which this app never shows and NVDA would read digit by digit.
/// </summary>
public static class ArabicFormat
{
    /// <summary>The one culture used for every formatted string in the app.</summary>
    public static readonly CultureInfo Culture = Create();

    private static CultureInfo Create()
    {
        var culture = (CultureInfo)CultureInfo.GetCultureInfo("ar-SY").Clone();
        var numbers = (NumberFormatInfo)culture.NumberFormat.Clone();
        numbers.NativeDigits = new[] { "0", "1", "2", "3", "4", "5", "6", "7", "8", "9" };
        numbers.DigitSubstitution = DigitShapes.None;
        culture.NumberFormat = numbers;
        return CultureInfo.ReadOnly(culture);
    }
}
