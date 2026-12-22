using GhNvda.Contracts.Formatting;

namespace GhNvda.App.Controls;

/// <summary>
/// The one way the app shows a code change: a read-only text pane whose every line starts with the line
/// number and a marker, so a reader can follow a diff with the arrow keys alone.
/// Side-by-side diff tables are refused on purpose: they force horizontal navigation and columns on a
/// screen reader, and the study rules them out.
/// </summary>
public class DiffPane : ReadOnlyTextPane
{
    /// <summary>Parses a unified diff and shows it as numbered, marked lines.</summary>
    public void SetDiff(string unifiedDiff)
    {
        var lines = DiffFormatter.Parse(unifiedDiff);
        SetReadableText(DiffFormatter.ToText(lines));
    }

    /// <summary>Shows lines that were already parsed, for a screen that keeps them.</summary>
    public void SetDiffLines(IReadOnlyList<DiffLine> lines) => SetReadableText(DiffFormatter.ToText(lines));

    /// <summary>The added and removed line counts, for the sentence above the pane.</summary>
    public static (int Added, int Removed) CountsOf(string unifiedDiff) => DiffFormatter.Counts(DiffFormatter.Parse(unifiedDiff));
}
