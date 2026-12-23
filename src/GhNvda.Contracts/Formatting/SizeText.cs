using System.Globalization;
using GhNvda.Contracts.Localization;

namespace GhNvda.Contracts.Formatting;

/// <summary>
/// Turns a byte count into the Arabic sentence a file size is read as.
/// Units are written in full, because NVDA reads an abbreviation letter by letter ("12 ك.ب" is four
/// sounds that mean nothing), and every number goes through <see cref="NumberText"/>, so no size can
/// carry Arabic-Indic digits. A value of ten or more is rounded to a whole number: a download that is
/// 101.3 megabytes is 101 megabytes to the person waiting for it.
/// </summary>
public static class SizeText
{
    private const long Kilobyte = 1024;

    private const long Megabyte = 1024 * Kilobyte;

    private const long Gigabyte = 1024 * Megabyte;

    /// <summary>The size as one Arabic phrase, in the largest unit that keeps it above one.</summary>
    public static string Format(long bytes)
    {
        if (bytes < 0)
        {
            bytes = 0;
        }

        if (bytes < Kilobyte)
        {
            return Strings.Format(Ar.Progress.Unit.Byte, NumberText.Format(bytes));
        }

        if (bytes < Megabyte)
        {
            return Strings.Format(Ar.Progress.Unit.Kilobyte, Amount(bytes / (double)Kilobyte));
        }

        if (bytes < Gigabyte)
        {
            return Strings.Format(Ar.Progress.Unit.Megabyte, Amount(bytes / (double)Megabyte));
        }

        return Strings.Format(Ar.Progress.Unit.Gigabyte, Amount(bytes / (double)Gigabyte));
    }

    /// <summary>
    /// One decimal below ten and none above it, with Latin digits and no thousands separator.
    /// The decimal separator is a Latin point, which is what the invariant culture writes and what a
    /// screen reader says as "point".
    /// </summary>
    private static string Amount(double value)
    {
        var rounded = value >= 10
            ? Math.Round(value, 0, MidpointRounding.AwayFromZero)
            : Math.Round(value, 1, MidpointRounding.AwayFromZero);

        return rounded.ToString("0.#", CultureInfo.InvariantCulture);
    }
}
