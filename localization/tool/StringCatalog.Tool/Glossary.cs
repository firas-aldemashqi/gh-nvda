using System.Text;
using System.Text.Json;

namespace StringCatalog;

public static class Glossary
{
    public static IReadOnlyList<GlossaryTerm> Load(string path)
    {
        if (!File.Exists(path))
        {
            return [];
        }

        using var document = JsonDocument.Parse(File.ReadAllText(path));
        var terms = new List<GlossaryTerm>();

        if (!document.RootElement.TryGetProperty("terms", out var array))
        {
            return terms;
        }

        foreach (var element in array.EnumerateArray())
        {
            var forbidden = element.TryGetProperty("forbidden", out var list)
                ? list.EnumerateArray().Select(v => v.GetString() ?? string.Empty).Where(v => v.Length > 0).ToArray()
                : [];

            terms.Add(new GlossaryTerm(
                element.GetProperty("latin").GetString() ?? string.Empty,
                element.GetProperty("arabic").GetString() ?? string.Empty,
                forbidden,
                element.TryGetProperty("note", out var note) ? note.GetString() ?? string.Empty : string.Empty));
        }

        return terms;
    }

    public static void WriteMarkdown(string path, string glossaryPath)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(glossaryPath));
        var root = document.RootElement;
        var terms = Load(glossaryPath);
        var builder = new StringBuilder();

        builder.AppendLine("# قاموس المصطلحات");
        builder.AppendLine();
        builder.AppendLine("مرجع المصطلح الواحد: كل مصطلح له ترجمة عربية واحدة ثابتة، وهي نفسها في النصوص والأخطاء وأسماء عناصر قارئ الشاشة.");
        builder.AppendLine();

        if (root.TryGetProperty("policy", out var policy))
        {
            builder.AppendLine("## السياسة");
            builder.AppendLine();
            foreach (var item in policy.EnumerateObject())
            {
                builder.AppendLine($"- **{item.Name}**: {item.Value.GetString()}");
            }

            builder.AppendLine();
        }

        builder.AppendLine("## المصطلحات");
        builder.AppendLine();
        builder.AppendLine("| المصطلح | العربية الثابتة | بديل مرفوض | ملاحظة |");
        builder.AppendLine("| --- | --- | --- | --- |");
        foreach (var term in terms)
        {
            var forbidden = term.Forbidden.Count == 0 ? "لا شيء" : string.Join("، ", term.Forbidden);
            builder.AppendLine($"| {term.Latin} | {term.Arabic} | {forbidden} | {term.Note} |");
        }

        File.WriteAllText(path, builder.ToString(), new UTF8Encoding(false));
    }
}
