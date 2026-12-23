using GhNvda.Contracts.Formatting;

namespace GhNvda.Services.Code;

/// <summary>
/// The diff of an edit, built locally from the two texts the app already holds: the file as it was read
/// from the branch, and the file as the user left it in the editor.
///
/// Why locally and not from GitHub: a commit that does not exist yet has no diff on the server, and the
/// one moment a reader must be able to check is *before* the write. So the same shape GitHub sends
/// (<see cref="DiffLine"/> lists) is produced here, and the review screen renders it through the app's
/// one diff pane, exactly like a commit read back from GitHub.
///
/// The algorithm is a line-level longest-common-subsequence diff with three lines of context, trimmed by
/// the common prefix and suffix first. Two bounds keep a huge file from becoming a huge allocation: the
/// trim happens before the table is sized, and past <see cref="MaxMatrixCells"/> the changed middle is
/// reported as one removed block followed by one added block. That is a correct diff, only not the
/// smallest one, which is the right trade for a review pane.
/// </summary>
public static class LineDiff
{
    /// <summary>How many unchanged lines surround each block of change, as git does by default.</summary>
    public const int ContextLines = 3;

    /// <summary>
    /// The largest LCS table this will allocate. Past it the changed middle is one replaced block, so a
    /// pasted megabyte cannot turn into a gigabyte of integers on the UI thread.
    /// </summary>
    private const long MaxMatrixCells = 4_000_000;

    /// <summary>
    /// The lines of a text, with CRLF and CR normalized to LF and the single trailing empty line that a
    /// final newline produces dropped. An empty text has no lines at all, which is what makes an empty
    /// file and a file of one blank line different diffs.
    /// </summary>
    public static IReadOnlyList<string> SplitLines(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return Array.Empty<string>();
        }

        var normalized = text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');
        var parts = normalized.Split('\n');

        return parts.Length > 0 && parts[^1].Length == 0 ? parts[..^1] : parts;
    }

    /// <summary>
    /// The diff between two texts, as numbered lines with hunk headers: the shape
    /// <see cref="DiffFormatter.ToText"/> renders for the diff pane.
    /// </summary>
    public static IReadOnlyList<DiffLine> Between(string? oldText, string? newText)
    {
        var oldLines = SplitLines(oldText);
        var newLines = SplitLines(newText);

        return Hunks(Script(oldLines, newLines));
    }

    /// <summary>What one line of the script does, and which line of each side it is.</summary>
    private enum StepKind
    {
        Same,
        Removed,
        Added,
    }

    /// <summary>One step of the edit script: the kind, the line on each side, and the line's own text.</summary>
    private readonly record struct Step(StepKind Kind, int OldIndex, int NewIndex, string Text);

    /// <summary>
    /// The edit script between two line lists: common prefix, the differing middle, then common suffix.
    /// The suffix is matched from the end so an append-only edit stays a one-line addition instead of a
    /// rewritten file.
    /// </summary>
    private static List<Step> Script(IReadOnlyList<string> oldLines, IReadOnlyList<string> newLines)
    {
        var script = new List<Step>();

        var prefix = 0;

        while (prefix < oldLines.Count
            && prefix < newLines.Count
            && string.Equals(oldLines[prefix], newLines[prefix], StringComparison.Ordinal))
        {
            prefix++;
        }

        var suffix = 0;

        while (suffix < oldLines.Count - prefix
            && suffix < newLines.Count - prefix
            && string.Equals(oldLines[oldLines.Count - 1 - suffix], newLines[newLines.Count - 1 - suffix], StringComparison.Ordinal))
        {
            suffix++;
        }

        for (var index = 0; index < prefix; index++)
        {
            script.Add(new Step(StepKind.Same, index, index, oldLines[index]));
        }

        var oldMiddle = oldLines.Count - prefix - suffix;
        var newMiddle = newLines.Count - prefix - suffix;

        if (oldMiddle > 0 && newMiddle > 0 && (long)oldMiddle * newMiddle <= MaxMatrixCells)
        {
            AppendMiddle(script, oldLines, newLines, prefix, oldMiddle, newMiddle);
        }
        else
        {
            for (var index = 0; index < oldMiddle; index++)
            {
                script.Add(new Step(StepKind.Removed, prefix + index, -1, oldLines[prefix + index]));
            }

            for (var index = 0; index < newMiddle; index++)
            {
                script.Add(new Step(StepKind.Added, -1, prefix + index, newLines[prefix + index]));
            }
        }

        for (var index = 0; index < suffix; index++)
        {
            var oldIndex = oldLines.Count - suffix + index;
            var newIndex = newLines.Count - suffix + index;

            script.Add(new Step(StepKind.Same, oldIndex, newIndex, oldLines[oldIndex]));
        }

        return script;
    }

    /// <summary>Walks the LCS table to turn the differing middle into same, removed and added steps.</summary>
    private static void AppendMiddle(
        List<Step> script,
        IReadOnlyList<string> oldLines,
        IReadOnlyList<string> newLines,
        int offset,
        int oldCount,
        int newCount)
    {
        var table = new int[oldCount + 1, newCount + 1];

        for (var oldIndex = oldCount - 1; oldIndex >= 0; oldIndex--)
        {
            for (var newIndex = newCount - 1; newIndex >= 0; newIndex--)
            {
                table[oldIndex, newIndex] = string.Equals(
                    oldLines[offset + oldIndex],
                    newLines[offset + newIndex],
                    StringComparison.Ordinal)
                    ? table[oldIndex + 1, newIndex + 1] + 1
                    : Math.Max(table[oldIndex + 1, newIndex], table[oldIndex, newIndex + 1]);
            }
        }

        var old = 0;
        var added = 0;

        while (old < oldCount && added < newCount)
        {
            if (string.Equals(oldLines[offset + old], newLines[offset + added], StringComparison.Ordinal))
            {
                script.Add(new Step(StepKind.Same, offset + old, offset + added, oldLines[offset + old]));
                old++;
                added++;
            }
            else if (table[old + 1, added] >= table[old, added + 1])
            {
                script.Add(new Step(StepKind.Removed, offset + old, -1, oldLines[offset + old]));
                old++;
            }
            else
            {
                script.Add(new Step(StepKind.Added, -1, offset + added, newLines[offset + added]));
                added++;
            }
        }

        while (old < oldCount)
        {
            script.Add(new Step(StepKind.Removed, offset + old, -1, oldLines[offset + old]));
            old++;
        }

        while (added < newCount)
        {
            script.Add(new Step(StepKind.Added, -1, offset + added, newLines[offset + added]));
            added++;
        }
    }

    /// <summary>
    /// Groups the script into hunks: every run of changes, widened by <see cref="ContextLines"/> lines
    /// of context on each side, and a hunk header in front of each group.
    /// </summary>
    private static List<DiffLine> Hunks(List<Step> script)
    {
        var lines = new List<DiffLine>();
        var changed = new List<int>();

        for (var index = 0; index < script.Count; index++)
        {
            if (script[index].Kind != StepKind.Same)
            {
                changed.Add(index);
            }
        }

        if (changed.Count == 0)
        {
            return lines;
        }

        var start = -1;
        var end = -1;

        foreach (var index in changed)
        {
            if (start < 0)
            {
                start = Math.Max(0, index - ContextLines);
                end = Math.Min(script.Count - 1, index + ContextLines);
                continue;
            }

            if (index - ContextLines <= end + 1)
            {
                end = Math.Min(script.Count - 1, index + ContextLines);
                continue;
            }

            AppendHunk(script, start, end, lines);
            start = Math.Max(0, index - ContextLines);
            end = Math.Min(script.Count - 1, index + ContextLines);
        }

        AppendHunk(script, start, end, lines);

        return lines;
    }

    /// <summary>Writes one hunk: its header, then its lines with the numbers of the side each belongs to.</summary>
    private static void AppendHunk(List<Step> script, int start, int end, List<DiffLine> lines)
    {
        var oldCount = 0;
        var newCount = 0;
        var oldStart = 0;
        var newStart = 0;

        for (var index = start; index <= end; index++)
        {
            var step = script[index];

            if (step.Kind != StepKind.Added)
            {
                if (oldCount == 0)
                {
                    oldStart = step.OldIndex + 1;
                }

                oldCount++;
            }

            if (step.Kind != StepKind.Removed)
            {
                if (newCount == 0)
                {
                    newStart = step.NewIndex + 1;
                }

                newCount++;
            }
        }

        lines.Add(new DiffLine(
            null,
            null,
            DiffLineKind.HunkHeader,
            "@@ -" + oldStart + "," + oldCount + " +" + newStart + "," + newCount + " @@"));

        for (var index = start; index <= end; index++)
        {
            var step = script[index];

            lines.Add(step.Kind switch
            {
                StepKind.Added => new DiffLine(null, step.NewIndex + 1, DiffLineKind.Added, step.Text),
                StepKind.Removed => new DiffLine(step.OldIndex + 1, null, DiffLineKind.Removed, step.Text),
                _ => new DiffLine(step.OldIndex + 1, step.NewIndex + 1, DiffLineKind.Context, step.Text),
            });
        }
    }
}
