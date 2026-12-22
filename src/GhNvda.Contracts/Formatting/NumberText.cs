using System.Globalization;

namespace GhNvda.Contracts.Formatting;

/// <summary>
/// Formats numbers with Latin digits only (0-9), whatever the machine culture is.
/// The user fixed this: Arabic-Indic digits are never produced anywhere in the app.
/// Every number that reaches the screen goes through here, so there is one place to audit.
/// </summary>
public static class NumberText
{
    /// <summary>One integer, Latin digits.</summary>
    public static string Format(int value) => value.ToString(CultureInfo.InvariantCulture);

    /// <summary>One long integer, Latin digits.</summary>
    public static string Format(long value) => value.ToString(CultureInfo.InvariantCulture);

    /// <summary>One decimal, Latin digits, no thousands separator.</summary>
    public static string Format(decimal value) => value.ToString(CultureInfo.InvariantCulture);

    /// <summary>Two digits with a leading zero, for hours, minutes and seconds.</summary>
    public static string TwoDigits(int value) => value.ToString("00", CultureInfo.InvariantCulture);
}
