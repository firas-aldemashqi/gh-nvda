using System.Text;
using System.Text.RegularExpressions;
using GhNvda.Contracts.Formatting;
using GhNvda.Contracts.Localization;

namespace GhNvda.Services.Issues;

/// <summary>
/// The Markdown preview the issue form offers before anything is posted: the description as a reader
/// hears it, one line per fact, with every formatting mark taken out and every structure said in words.
///
/// Why a preview is not a rendering: this app has no HTML surface and no new dependency may be added for
/// one. What a screen-reader user needs before posting is to hear what the text will look like once
/// GitHub draws it, and what the marks in it mean, so this turns each Markdown construct into one Arabic
/// sentence and leaves the words themselves untouched. Nothing here reaches GitHub, and nothing here
/// changes what is sent: the posted text is exactly what was typed.
/// </summary>
public static class MarkdownPreview
{
    private static readonly Regex OrderedItem = new(@"^(?<number>\d{1,3})[.)]\s+(?<text>.*)$", RegexOptions.CultureInvariant);

    private static readonly Regex Image = new(@"!\[(?<alt>[^\]]*)\]\((?<url>[^)\s]+)[^)]*\)", RegexOptions.CultureInvariant);

    private static readonly Regex Link = new(@"\[(?<text>[^\]]*)\]\((?<url>[^)\s]+)[^)]*\)", RegexOptions.CultureInvariant);

    private static readonly Regex HtmlTag = new(@"<[^>]*>", RegexOptions.CultureInvariant);

    /// <summary>
    /// The preview of one description: one line per construct, in the order the text has them. A null or
    /// blank description previews as nothing at all, so the screen can say there is nothing to preview
    /// instead of showing an empty list.
    /// </summary>
    public static IReadOnlyList<string> Render(string? markdown)
    {
        var lines = new List<string>();

        if (string.IsNullOrWhiteSpace(markdown))
        {
            return lines;
        }

        var text = markdown!.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');
        var inCode = false;

        foreach (var raw in text.Split('\n'))
        {
            var line = raw.TrimEnd();

            if (IsFence(line))
            {
                inCode = !inCode;
                lines.Add(inCode ? Ar.Issue.Preview.CodeStart : Ar.Issue.Preview.CodeEnd);
                continue;
            }

            if (inCode)
            {
                // A code block is shown as it is: its characters are the content, and stripping them would
                // change what the reader is checking before posting.
                lines.Add(line);
                continue;
            }

            if (line.Trim().Length == 0)
            {
                lines.Add(string.Empty);
                continue;
            }

            var trimmed = line.TrimStart();

            if (HeadingLevel(trimmed, out var level, out var headingText))
            {
                lines.Add(Strings.Format(Ar.Issue.Preview.Heading, NumberText.Format(level), Bidi.Isolate(Inline(headingText))));
                continue;
            }

            if (trimmed.StartsWith('>'))
            {
                lines.Add(Strings.Format(Ar.Issue.Preview.Quote, Bidi.Isolate(Inline(trimmed.TrimStart('>').Trim()))));
                continue;
            }

            if (IsRule(trimmed))
            {
                lines.Add(Ar.Issue.Preview.Rule);
                continue;
            }

            if (IsBullet(trimmed))
            {
                lines.Add(Strings.Format(Ar.Issue.Preview.Bullet, Bidi.Isolate(Inline(trimmed[2..].Trim()))));
                continue;
            }

            var ordered = OrderedItem.Match(trimmed);

            if (ordered.Success)
            {
                lines.Add(Strings.Format(
                    Ar.Issue.Preview.Ordered,
                    ordered.Groups["number"].Value,
                    Bidi.Isolate(Inline(ordered.Groups["text"].Value.Trim()))));
                continue;
            }

            if (trimmed.StartsWith('|'))
            {
                lines.Add(Strings.Format(Ar.Issue.Preview.TableRow, Bidi.Isolate(Cells(trimmed))));
                continue;
            }

            lines.Add(Bidi.Isolate(Inline(line.Trim())));
        }

        return lines;
    }

    /// <summary>The whole preview as the one block of text the pane shows.</summary>
    public static string RenderText(string? markdown) => string.Join(Environment.NewLine, Render(markdown));

    /// <summary>True when there is nothing to preview, so the screen says so instead of showing an empty box.</summary>
    public static bool IsEmpty(string? markdown) => string.IsNullOrWhiteSpace(markdown);

    private static bool IsFence(string line)
    {
        var trimmed = line.TrimStart();

        return trimmed.StartsWith("```", StringComparison.Ordinal) || trimmed.StartsWith("~~~", StringComparison.Ordinal);
    }

    private static bool IsBullet(string trimmed) =>
        trimmed.Length > 2
        && (trimmed[0] == '-' || trimmed[0] == '*' || trimmed[0] == '+')
        && trimmed[1] == ' ';

    private static bool IsRule(string trimmed)
    {
        if (trimmed.Length < 3)
        {
            return false;
        }

        var mark = trimmed[0];

        if (mark is not ('-' or '*' or '_'))
        {
            return false;
        }

        foreach (var character in trimmed)
        {
            if (character != mark)
            {
                return false;
            }
        }

        return true;
    }

    private static bool HeadingLevel(string trimmed, out int level, out string text)
    {
        level = 0;
        text = string.Empty;

        while (level < trimmed.Length && trimmed[level] == '#')
        {
            level++;
        }

        if (level == 0 || level > 6 || level >= trimmed.Length || trimmed[level] != ' ')
        {
            level = 0;
            return false;
        }

        text = trimmed[(level + 1)..].Trim();
        return true;
    }

    private static string Cells(string row)
    {
        var cells = new List<string>();

        foreach (var cell in row.Trim().Trim('|').Split('|'))
        {
            var value = Inline(cell.Trim());

            if (value.Length > 0)
            {
                cells.Add(value);
            }
        }

        return IssueText.Join(cells);
    }

    /// <summary>
    /// One line of text with its marks taken out and its links and images said in words. The words stay
    /// exactly as they were typed, including Arabic punctuation and Latin identifiers.
    /// </summary>
    private static string Inline(string value)
    {
        if (value.Length == 0)
        {
            return value;
        }

        var builder = new StringBuilder();
        var position = 0;

        foreach (Match match in Image.Matches(value))
        {
            builder.Append(Clean(value[position..match.Index]));
            builder.Append(Strings.Format(
                Ar.Issue.Preview.Image,
                Bidi.Isolate(match.Groups["alt"].Value.Length == 0 ? match.Groups["url"].Value : match.Groups["alt"].Value),
                Bidi.Isolate(match.Groups["url"].Value)));
            position = match.Index + match.Length;
        }

        builder.Append(Clean(value[position..]));

        var withLinks = builder.ToString();
        builder.Clear();
        position = 0;

        foreach (Match match in Link.Matches(withLinks))
        {
            builder.Append(withLinks[position..match.Index]);
            builder.Append(Strings.Format(
                Ar.Issue.Preview.Link,
                Bidi.Isolate(match.Groups["text"].Value),
                Bidi.Isolate(match.Groups["url"].Value)));
            position = match.Index + match.Length;
        }

        builder.Append(withLinks[position..]);

        return builder.ToString().Trim();
    }

    /// <summary>The text without the marks that carry no words: emphasis, code spans and HTML tags.</summary>
    private static string Clean(string value)
    {
        if (value.Length == 0)
        {
            return value;
        }

        var cleaned = HtmlTag.Replace(value, string.Empty);
        cleaned = cleaned.Replace("**", string.Empty, StringComparison.Ordinal);
        cleaned = cleaned.Replace("__", string.Empty, StringComparison.Ordinal);
        cleaned = cleaned.Replace("*", string.Empty, StringComparison.Ordinal);
        cleaned = cleaned.Replace("_", string.Empty, StringComparison.Ordinal);
        cleaned = cleaned.Replace("`", string.Empty, StringComparison.Ordinal);

        return cleaned;
    }
}
