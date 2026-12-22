using GhNvda.Contracts.Formatting;
using GhNvda.Contracts.Localization;
using Xunit;

namespace GhNvda.Tests;

/// <summary>
/// The user fixed Latin digits. These tests fail the moment anything starts producing Arabic-Indic ones,
/// whatever the machine culture is.
/// </summary>
public class NumberTextTests
{
    [Theory]
    [InlineData(0, "0")]
    [InlineData(7, "7")]
    [InlineData(25, "25")]
    [InlineData(1000, "1000")]
    public void IntegersUseLatinDigits(int value, string expected)
    {
        Assert.Equal(expected, NumberText.Format(value));
        Assert.DoesNotContain('\u0660', NumberText.Format(value));
    }

    [Fact]
    public void TwoDigitsPadsWithALatinZero()
    {
        Assert.Equal("05", NumberText.TwoDigits(5));
        Assert.Equal("19", NumberText.TwoDigits(19));
    }

    [Fact]
    public void FormattedSentencesKeepLatinDigits()
    {
        var text = Strings.Format(Ar.Repo.List.Loaded, 12);

        Assert.Contains("12", text, StringComparison.Ordinal);
        Assert.DoesNotContain('\u0661', text);
    }

    [Fact]
    public void DateTextUsesTheArabicMonthNameAndLatinDigits()
    {
        var value = new DateTimeOffset(2026, 12, 22, 19, 40, 0, TimeSpan.FromHours(3));
        var text = DateText.Format(value);

        Assert.Contains("2026", text, StringComparison.Ordinal);
        Assert.Contains(DateText.MonthName(12), text, StringComparison.Ordinal);
        Assert.DoesNotContain('\u0662', text);
    }
}
