using System.Text.Json;
using System.Text.RegularExpressions;

namespace StringCatalog;

public sealed class CatalogError(string code, string message) : Exception($"{code}: {message}")
{
    public string Code { get; } = code;
}

public sealed record Entry(string Key, string Value);

public sealed class Catalog
{
    private static readonly Regex KeyPattern =
        new(@"^[A-Z][A-Za-z0-9]*(\.[A-Z][A-Za-z0-9]*)+$", RegexOptions.Compiled);

    private static readonly Regex Placeholder = new(@"\{(\d+)\}", RegexOptions.Compiled);

    private static readonly HashSet<string> CSharpKeywords = new(StringComparer.Ordinal)
    {
        "abstract","as","base","bool","break","byte","case","catch","char","checked","class","const",
        "continue","decimal","default","delegate","do","double","else","enum","event","explicit",
        "extern","false","finally","fixed","float","for","foreach","goto","if","implicit","in","int",
        "interface","internal","is","lock","long","namespace","new","null","object","operator","out",
        "override","params","private","protected","public","readonly","ref","return","sbyte","sealed",
        "short","sizeof","stackalloc","static","string","struct","switch","this","throw","true","try",
        "typeof","uint","ulong","unchecked","unsafe","ushort","using","virtual","void","volatile","while",
        "Ar","ArKeys","Strings","System","Value","Values","Key","Keys","Get","Format"
    };

    public IReadOnlyList<Entry> Entries { get; }
    public IReadOnlyDictionary<string, string> ByKey { get; }

    private Catalog(List<Entry> entries)
    {
        Entries = entries;
        ByKey = entries.ToDictionary(e => e.Key, e => e.Value, StringComparer.Ordinal);
    }

    public static Catalog Load(string path)
    {
        if (!File.Exists(path))
        {
            throw new CatalogError("GHSTR100", $"catalog not found: {path}");
        }

        using var document = JsonDocument.Parse(File.ReadAllText(path));
        if (document.RootElement.ValueKind != JsonValueKind.Object)
        {
            throw new CatalogError("GHSTR101", "catalog root must be a JSON object of key to string");
        }

        var entries = new List<Entry>();
        var seen = new HashSet<string>(StringComparer.Ordinal);

        foreach (var property in document.RootElement.EnumerateObject())
        {
            if (!seen.Add(property.Name))
            {
                throw new CatalogError("GHSTR003", $"duplicate key: {property.Name}");
            }

            if (property.Value.ValueKind != JsonValueKind.String)
            {
                throw new CatalogError("GHSTR102", $"value of {property.Name} must be a string");
            }

            entries.Add(new Entry(property.Name, property.Value.GetString()!));
        }

        return new Catalog(entries);
    }

    public IEnumerable<CatalogError> Validate(IReadOnlyList<GlossaryTerm> glossary)
    {
        var keys = ByKey.Keys.ToList();

        foreach (var entry in Entries)
        {
            if (string.IsNullOrWhiteSpace(entry.Key))
            {
                yield return new CatalogError("GHSTR001", "empty key");
                continue;
            }

            if (!KeyPattern.IsMatch(entry.Key))
            {
                yield return new CatalogError("GHSTR002",
                    $"key '{entry.Key}' must be PascalCase segments separated by dots, at least two segments");
            }

            foreach (var segment in entry.Key.Split('.'))
            {
                if (CSharpKeywords.Contains(segment))
                {
                    yield return new CatalogError("GHSTR006",
                        $"key '{entry.Key}' uses '{segment}', which cannot become a C# member name");
                }
            }

            if (entry.Value.Length == 0)
            {
                yield return new CatalogError("GHSTR009", $"key '{entry.Key}' has an empty value");
            }
            else if (entry.Value != entry.Value.Trim())
            {
                yield return new CatalogError("GHSTR009", $"key '{entry.Key}' has leading or trailing whitespace");
            }

            if (entry.Value.Contains('!', StringComparison.Ordinal))
            {
                yield return new CatalogError("GHSTR008", $"key '{entry.Key}' contains an exclamation mark");
            }

            if (entry.Value.Any(IsArabicIndicDigit))
            {
                yield return new CatalogError("GHSTR007", $"key '{entry.Key}' contains Arabic-Indic digits; use 0-9");
            }

            var expected = 0;
            foreach (Match match in Placeholder.Matches(entry.Value))
            {
                var index = int.Parse(match.Groups[1].Value);
                if (index != expected)
                {
                    yield return new CatalogError("GHSTR004",
                        $"key '{entry.Key}' has placeholder {{{index}}} where {{{expected}}} was expected; placeholders must be {0}, {1}, {2} in order");
                    break;
                }

                expected++;
            }

            var withoutPlaceholders = Placeholder.Replace(entry.Value, string.Empty);
            if (withoutPlaceholders.Contains('{', StringComparison.Ordinal) ||
                withoutPlaceholders.Contains('}', StringComparison.Ordinal))
            {
                yield return new CatalogError("GHSTR004", $"key '{entry.Key}' has an unbalanced brace");
            }

            foreach (var term in glossary)
            {
                foreach (var rejected in term.Forbidden)
                {
                    if (entry.Value.Contains(rejected, StringComparison.Ordinal))
                    {
                        yield return new CatalogError("GHSTR020",
                            $"key '{entry.Key}' uses the rejected variant '{rejected}' for '{term.Latin}'; use '{term.Arabic}'");
                    }
                }
            }
        }

        foreach (var key in keys)
        {
            var prefix = key + ".";
            var shadow = keys.FirstOrDefault(other =>
                other.Length > prefix.Length && other.StartsWith(prefix, StringComparison.Ordinal));
            if (shadow is not null)
            {
                yield return new CatalogError("GHSTR005",
                    $"key '{key}' is a prefix of '{shadow}', so it cannot be both a member and a class");
            }
        }
    }

    public static bool IsArabicIndicDigit(char c) =>
        c is >= '\u0660' and <= '\u0669' or >= '\u06F0' and <= '\u06F9';
}

public sealed record GlossaryTerm(string Latin, string Arabic, IReadOnlyList<string> Forbidden, string Note);
