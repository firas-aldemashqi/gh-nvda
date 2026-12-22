using System.Globalization;
using System.Text;

namespace GhNvda.Contracts.Formatting;

/// <summary>What one line of a diff is.</summary>
public enum DiffLineKind
{
    /// <summary>A line both sides share.</summary>
    Context,

    /// <summary>A line only the new side has.</summary>
    Added,

    /// <summary>A line only the old side has.</summary>
    Removed,

    /// <summary>A hunk header: where in the file this block starts.</summary>
    HunkHeader,
}

/// <summary>One line of a diff, with the line numbers it has on each side.</summary>
public sealed record DiffLine(int? OldNumber, int? NewNumber, DiffLineKind Kind, string Text)
{
    /// <summary>The single character that marks the line in a read-only pane.</summary>
    public string Marker => Kind switch
    {
        DiffLineKind.Added => "+",
        DiffLineKind.Removed => "-",
        DiffLineKind.HunkHeader => "@",
        _ => " ",
    };
}

/// <summary>
/// Turns a unified diff into the one thing a screen reader can follow: a flat list of numbered lines,
/// each marked as added, removed or context. Side-by-side diff tables are refused by design: they force
/// horizontal navigation and columns on a reader.
///
/// Pure logic, no WPF, so the tests run anywhere.
/// </summary>
public static class DiffFormatter
{
    /// <summary>Parses a unified diff. Unparseable lines become context lines rather than being dropped.</summary>
    public static IReadOnlyList<DiffLine> Parse(string unifiedDiff)
    {
        var lines = new List<DiffLine>();

        if (string.IsNullOrEmpty(unifiedDiff))
        {
            return lines;
        }

        var oldNumber = 0;
        var newNumber = 0;

        foreach (var raw in unifiedDiff.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n'))
        {
            if (raw.StartsWith("@@", StringComparison.Ordinal))
            {
                if (TryReadHunkHeader(raw, out var oldStart, out var newStart))
                {
                    oldNumber = oldStart;
                    newNumber = newStart;
                }

                lines.Add(new DiffLine(null, null, DiffLineKind.HunkHeader, raw));
                continue;
            }

            if (raw.StartsWith("---", StringComparison.Ordinal) || raw.StartsWith("+++", StringComparison.Ordinal))
            {
                // File headers carry no line numbers and only repeat the paths.
                continue;
            }

            if (raw.StartsWith('+'))
            {
                lines.Add(new DiffLine(null, newNumber++, DiffLineKind.Added, raw[1..]));
                continue;
            }

            if (raw.StartsWith('-'))
            {
                lines.Add(new DiffLine(oldNumber++, null, DiffLineKind.Removed, raw[1..]));
                continue;
            }

            var text = raw.StartsWith(' ') ? raw[1..] : raw;
            lines.Add(new DiffLine(oldNumber++, newNumber++, DiffLineKind.Context, text));
        }

        return lines;
    }

    /// <summary>
    /// Renders the lines as the text a pane shows: the line number, the marker, then the code.
    /// Numbers are Latin digits.
    /// </summary>
    public static string ToText(IReadOnlyList<DiffLine> lines)
    {
        var builder = new StringBuilder();

        foreach (var line in lines)
        {
            if (line.Kind == DiffLineKind.HunkHeader)
            {
                builder.Append(line.Marker).Append(' ').Append(line.Text).Append('\n');
                continue;
            }

            var number = line.NewNumber ?? line.OldNumber ?? 0;
            builder.Append(number.ToString(CultureInfo.InvariantCulture).PadLeft(5, '0'));
            builder.Append(' ');
            builder.Append(line.Marker);
            builder.Append(' ');
            builder.Append(line.Text);
            builder.Append('\n');
        }

        return builder.ToString().TrimEnd('\n');
    }

    /// <summary>Counts what a summary line says: how many lines were added and how many removed.</summary>
    public static (int Added, int Removed) Counts(IReadOnlyList<DiffLine> lines)
    {
        var added = 0;
        var removed = 0;

        foreach (var line in lines)
        {
            if (line.Kind == DiffLineKind.Added)
            {
                added++;
            }
            else if (line.Kind == DiffLineKind.Removed)
            {
                removed++;
            }
        }

        return (added, removed);
    }

    private static bool TryReadHunkHeader(string header, out int oldStart, out int newStart)
    {
        oldStart = 0;
        newStart = 0;

        // "@@ -12,7 +12,9 @@ optional context"
        var minus = header.IndexOf('-', StringComparison.Ordinal);
        var plus = header.IndexOf('+', StringComparison.Ordinal);

        if (minus < 0 || plus < 0)
        {
            return false;
        }

        var oldPart = header[(minus + 1)..plus].Trim();
        var newPart = header[(plus + 1)..].Split(' ')[0].Trim();

        oldStart = ParseStart(oldPart);
        newStart = ParseStart(newPart);
        return true;
    }

    private static int ParseStart(string part)
    {
        var comma = part.IndexOf(',', StringComparison.Ordinal);
        var number = comma >= 0 ? part[..comma] : part;

        return int.TryParse(number, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) ? value : 0;
    }
}
