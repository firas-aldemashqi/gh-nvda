using System.IO;
using System.Text.RegularExpressions;
using Xunit;

namespace GhNvda.Tests;

/// <summary>
/// The shape of the three pull-request screens, read from their XAML and their code-behind, on a machine
/// with no window.
///
/// What is pinned here: every tab stop is numbered without a gap or a duplicate, the two forms are numbered
/// in the order they are written, every control a reader lands on carries exactly one accessible name, the
/// merge button comes after every other button because it is the one action that cannot be undone, and the
/// new-pull-request form is reachable from the list and from the shell.
///
/// What this cannot prove: that NVDA reads the names in that order on the real machine, and that the caret
/// in the diff pane lands on the line the screen says it does. Both need Windows.
/// </summary>
public class PullRequestScreensTests
{
    private static readonly string List = Path.Combine("Screens", "PullRequests", "PullRequestListView");

    private static readonly string Detail = Path.Combine("Screens", "PullRequests", "PullRequestDetailView");

    private static readonly string Compose = Path.Combine("Screens", "PullRequests", "PullRequestComposeView");

    private static readonly string[] Screens = { List, Detail, Compose };

    /// <summary>The controls a reader lands on, which are the ones that must be named and numbered.</summary>
    private static readonly Regex FocusableElement = new(
        @"<(TextBox|ComboBox|ListBox|Button|CheckBox|controls:ReadOnlyTextPane|controls:DiffPane)\b[^>]*?x:Name=""([A-Za-z0-9_]+)""[^>]*?>",
        RegexOptions.Singleline | RegexOptions.Compiled);

    private static readonly Regex TabIndexAttribute = new(@"TabIndex=""(\d+)""", RegexOptions.Compiled);

    [Fact]
    public void EveryPullRequestScreenNumbersItsTabStopsWithoutAGapOrADuplicate()
    {
        foreach (var screen in Screens)
        {
            var numbers = TabIndices(screen);

            Assert.True(numbers.Count >= 4, screen + " declares too few tab stops to be a screen");

            // A gap or a duplicate means the tab order has a stop nobody reaches or two stops that collide.
            Assert.Equal(Enumerable.Range(0, numbers.Count), numbers.OrderBy(number => number));
        }
    }

    [Fact]
    public void TheTwoFormsAreNumberedInTheOrderTheyAreWritten()
    {
        foreach (var screen in new[] { Compose, Detail })
        {
            var numbers = TabIndices(screen);

            // A form written top to bottom must be numbered 0..n-1 in the order it is written: NVDA follows
            // the tab order, so a form numbered any other way reads out of order.
            Assert.Equal(Enumerable.Range(0, numbers.Count), numbers);
        }
    }

    [Fact]
    public void EveryFocusableControlOnAPullRequestScreenHasOneAccessibleName()
    {
        var offenders = new List<string>();

        foreach (var screen in Screens)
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
    public void TheMergeButtonComesAfterEveryOtherButton()
    {
        var xaml = Read("AppXaml", Detail + ".xaml");

        var buttons = new Dictionary<string, int>(StringComparer.Ordinal);

        foreach (Match match in FocusableElement.Matches(xaml))
        {
            var name = match.Groups[2].Value;
            var tag = match.Value;

            if (!tag.StartsWith("<Button", StringComparison.Ordinal))
            {
                continue;
            }

            var index = TabIndexAttribute.Match(tag);
            Assert.True(index.Success, name + " has no tab index");

            buttons[name] = int.Parse(index.Groups[1].Value);
        }

        Assert.True(buttons.ContainsKey("MergeButton"), "the detail screen has no merge button");

        var merge = buttons["MergeButton"];

        foreach (var pair in buttons)
        {
            if (!string.Equals(pair.Key, "MergeButton", StringComparison.Ordinal))
            {
                Assert.True(pair.Value < merge, pair.Key + " is reached after the merge button");
            }
        }
    }

    [Fact]
    public void TheComposeScreenIsReachableFromTheListAndFromTheShell()
    {
        var ids = Read("AppSourceFull", Path.Combine("Shell", "ScreenIds.cs"));
        var factory = Read("AppSourceFull", Path.Combine("Shell", "ScreenFactory.cs"));
        var list = Read("AppSourceFull", Path.Combine("Screens", "PullRequests", "PullRequestListView.xaml.cs"));

        Assert.Contains("PullRequestCompose = \"pr.compose\"", ids, StringComparison.Ordinal);
        Assert.Contains("case ScreenIds.PullRequestCompose:", factory, StringComparison.Ordinal);
        Assert.Contains("new PullRequestComposeView(_context, pullRequestCompose)", factory, StringComparison.Ordinal);
        Assert.Contains("ScreenIds.PullRequestCompose", list, StringComparison.Ordinal);
        Assert.Contains("new PullRequestComposeParameter(", list, StringComparison.Ordinal);
    }

    [Fact]
    public void TheLineCommentIsAnchoredToTheLineTheCaretIsOn()
    {
        var code = Read("AppSourceFull", Path.Combine("Screens", "PullRequests", "PullRequestDetailView.xaml.cs"));

        // The target line comes from the caret inside the one diff pane, counted by the line breaks in the
        // text and not by the pane's layout, because a wrapped long line is one diff line and two of the
        // layout. The parsed lines are kept, so the count and the list cannot drift apart.
        Assert.Contains("private int CaretLineIndex()", code, StringComparison.Ordinal);
        Assert.Contains("if (text[position] == '\\n')", code, StringComparison.Ordinal);
        Assert.DoesNotContain("GetLineIndexFromCharacterIndex", code, StringComparison.Ordinal);
        Assert.Contains("DiffFormatter.Parse(", code, StringComparison.Ordinal);
        Assert.Contains("PullRequestText.SideOf(line)", code, StringComparison.Ordinal);
        Assert.Contains("new PullRequestLineCommentDraft(", code, StringComparison.Ordinal);
    }

    private static List<int> TabIndices(string screen) =>
        TabIndexAttribute
            .Matches(Read("AppXaml", screen + ".xaml"))
            .Select(match => int.Parse(match.Groups[1].Value))
            .ToList();

    private static string Read(params string[] parts) =>
        File.ReadAllText(Path.Combine(new[] { AppContext.BaseDirectory }.Concat(parts).ToArray()));
}
