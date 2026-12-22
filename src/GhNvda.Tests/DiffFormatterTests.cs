using GhNvda.Contracts.Formatting;
using Xunit;

namespace GhNvda.Tests;

/// <summary>
/// The diff pane is the one place a screen reader user reads code changes, so its shape is fixed here:
/// flat lines, a marker per line, and line numbers that follow the hunk header.
/// </summary>
public class DiffFormatterTests
{
    private const string Sample = "@@ -10,4 +10,5 @@\n context one\n-removed line\n+added line\n context two\n+second added\n";

    [Fact]
    public void LinesAreNumberedFromTheHunkHeader()
    {
        var lines = DiffFormatter.Parse(Sample);

        var context = lines.First(line => line.Kind == DiffLineKind.Context);
        Assert.Equal(10, context.OldNumber);
        Assert.Equal(10, context.NewNumber);

        var removed = lines.First(line => line.Kind == DiffLineKind.Removed);
        Assert.Equal(11, removed.OldNumber);
        Assert.Null(removed.NewNumber);

        var added = lines.First(line => line.Kind == DiffLineKind.Added);
        Assert.Null(added.OldNumber);
        Assert.Equal(11, added.NewNumber);
    }

    [Fact]
    public void EveryLineCarriesAMarker()
    {
        var lines = DiffFormatter.Parse(Sample);

        Assert.Equal("@", lines[0].Marker);
        Assert.Contains(lines, line => line.Marker == "+");
        Assert.Contains(lines, line => line.Marker == "-");
        Assert.Contains(lines, line => line.Marker == " ");
    }

    [Fact]
    public void FileHeadersAreDropped()
    {
        var lines = DiffFormatter.Parse("--- a/file.cs\n+++ b/file.cs\n@@ -1,1 +1,1 @@\n-old\n+new\n");

        Assert.DoesNotContain(lines, line => line.Text.StartsWith("---", StringComparison.Ordinal));
        Assert.DoesNotContain(lines, line => line.Text.StartsWith("+++", StringComparison.Ordinal));
    }

    [Fact]
    public void CountsAdditionsAndRemovals()
    {
        var (added, removed) = DiffFormatter.Counts(DiffFormatter.Parse(Sample));

        Assert.Equal(2, added);
        Assert.Equal(1, removed);
    }

    [Fact]
    public void TheTextStartsWithTheLineNumberAndTheMarker()
    {
        var text = DiffFormatter.ToText(DiffFormatter.Parse(Sample));
        var firstAdded = text.Split('\n').First(line => line.Contains("+ added line", StringComparison.Ordinal));

        Assert.StartsWith("00011 + added line", firstAdded, StringComparison.Ordinal);
        Assert.DoesNotContain('\u0661', text);
    }

    [Fact]
    public void AnEmptyDiffProducesNoLines()
    {
        Assert.Empty(DiffFormatter.Parse(string.Empty));
    }
}
