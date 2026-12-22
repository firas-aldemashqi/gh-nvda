using GhNvda.Contracts.Localization;

namespace GhNvda.Contracts.Formatting;

/// <summary>
/// Formats timestamps the way the study fixed them: day, Arabic month name, year, then the time.
/// Month names are catalog entries, and every number goes through <see cref="NumberText"/>, so nothing
/// here can produce Arabic-Indic digits.
/// </summary>
public static class DateText
{
    /// <summary>Date and local time in one sentence.</summary>
    public static string Format(DateTimeOffset value)
    {
        var local = value.ToLocalTime();
        return Strings.Format(
            Ar.Date.Pattern.DateTime,
            NumberText.Format(local.Day),
            MonthName(local.Month),
            NumberText.Format(local.Year),
            FormatTime(local));
    }

    /// <summary>Date only.</summary>
    public static string FormatDate(DateTimeOffset value)
    {
        var local = value.ToLocalTime();
        return Strings.Format(
            Ar.Date.Pattern.Date,
            NumberText.Format(local.Day),
            MonthName(local.Month),
            NumberText.Format(local.Year));
    }

    /// <summary>Local time as hours and minutes with Latin digits.</summary>
    public static string FormatTime(DateTimeOffset value)
    {
        var local = value.ToLocalTime();
        return NumberText.TwoDigits(local.Hour) + ":" + NumberText.TwoDigits(local.Minute);
    }

    /// <summary>
    /// The Arabic month name for a month number from 1 to 12.
    /// A switch on purpose: the catalog rule forbids building a key from a variable, because the
    /// validator and the compiler both need to see every key literally.
    /// </summary>
    public static string MonthName(int month) => month switch
    {
        1 => Ar.Date.Month.Jan,
        2 => Ar.Date.Month.Feb,
        3 => Ar.Date.Month.Mar,
        4 => Ar.Date.Month.Apr,
        5 => Ar.Date.Month.May,
        6 => Ar.Date.Month.Jun,
        7 => Ar.Date.Month.Jul,
        8 => Ar.Date.Month.Aug,
        9 => Ar.Date.Month.Sep,
        10 => Ar.Date.Month.Oct,
        11 => Ar.Date.Month.Nov,
        12 => Ar.Date.Month.Dec,
        _ => throw new ArgumentOutOfRangeException(nameof(month), month, "Month must be between 1 and 12."),
    };

    /// <summary>Minutes remaining until a moment, rounded down and never below zero.</summary>
    public static int MinutesUntil(DateTimeOffset value, DateTimeOffset now)
    {
        var span = value - now;
        return span <= TimeSpan.Zero ? 0 : (int)Math.Floor(span.TotalMinutes);
    }
}
