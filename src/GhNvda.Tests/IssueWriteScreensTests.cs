using System.IO;
using System.Text.RegularExpressions;
using Xunit;

namespace GhNvda.Tests;

/// <summary>
/// The shape of the two write screens, read from their XAML and their code-behind, on a machine with no
/// window. Three properties a screen reader depends on are pinned here: the fields are numbered in
/// reading order, every field carries exactly one accessible name, and no screen hard-codes Arabic text
/// instead of taking it from the catalog.
///
/// What this cannot prove: that NVDA reads the names in that order on the real machine. That is the one
/// check that needs Windows and Accessibility Insights.
/// </summary>
public class IssueWriteScreensTests
{
    private static readonly string[] WriteScreens =
    {
        Path.Combine("Screens", "Issues", "IssueComposeView"),
        Path.Combine("Screens", "Issues", "IssueDetailView"),
        Path.Combine("Screens", "Issues", "IssueEditView"),
    };

    /// <summary>The controls a reader lands on, which are the ones that must be named and numbered.</summary>
    private static readonly Regex FocusableElement = new(
        @"<(TextBox|ComboBox|ListBox|Button|controls:ReadOnlyTextPane)\b[^>]*?x:Name=""([A-Za-z0-9_]+)""",
        RegexOptions.Singleline | RegexOptions.Compiled);

    private static readonly Regex TabIndexAttribute = new(
        @"TabIndex=""(\d+)""",
        RegexOptions.Compiled);

    [Fact]
    public void TheWriteScreensNumberTheirFieldsInReadingOrder()
    {
        foreach (var screen in WriteScreens)
        {
            var xaml = Read("AppXaml", screen + ".xaml");
            var numbers = TabIndexAttribute.Matches(xaml).Select(match => int.Parse(match.Groups[1].Value)).ToList();

            Assert.True(numbers.Count >= 5, screen + " declares too few tab stops to be a form");

            // A form written top to bottom must be numbered 0..n-1 in the order it is written: a gap or a
            // duplicate means the tab order and the reading order disagree, and NVDA follows the tab order.
            Assert.Equal(Enumerable.Range(0, numbers.Count), numbers);
        }
    }

    [Fact]
    public void EveryFieldOnTheWriteScreensHasOneAccessibleName()
    {
        var offenders = new List<string>();

        foreach (var screen in WriteScreens)
        {
            var xaml = Read("AppXaml", screen + ".xaml");
            var code = Read("AppSourceFull", screen + ".xaml.cs");

            foreach (Match match in FocusableElement.Matches(xaml))
            {
                var name = match.Groups[2].Value;

                if (!code.Contains("SetName(" + name + ",", StringComparison.Ordinal))
                {
                    offenders.Add(screen + ": " + name + " has no accessible name");
                }
            }
        }

        Assert.True(offenders.Count == 0, string.Join(" | ", offenders));
    }

    [Fact]
    public void NoScreenHardCodesArabicText()
    {
        // Every word a person reads or hears comes from Resources/strings.ar.json. An Arabic character in a
        // XAML file means a sentence was written by hand, which is how a string escapes the catalog, the
        // digit rule and the bidi rule all at once.
        var offenders = new List<string>();

        foreach (var path in Directory.EnumerateFiles(
                     Path.Combine(AppContext.BaseDirectory, "AppXaml"),
                     "*.xaml",
                     SearchOption.AllDirectories))
        {
            var text = File.ReadAllText(path);

            if (text.Any(character => character is >= '\u0600' and <= '\u06FF'))
            {
                offenders.Add(Path.GetFileName(path));
            }
        }

        Assert.True(offenders.Count == 0, "Arabic text in XAML: " + string.Join(", ", offenders));
    }

    private static string Read(params string[] parts) =>
        File.ReadAllText(Path.Combine(new[] { AppContext.BaseDirectory }.Concat(parts).ToArray()));
}
