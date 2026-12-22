using System.Text.RegularExpressions;

namespace StringCatalog;

public static class SourceScanner
{
    private static readonly Regex DynamicLookup =
        new(@"Strings\.(?:Get|Format)\(\s*""([^""]+)""", RegexOptions.Compiled);

    public static IEnumerable<string> EnumerateSources(string root)
    {
        foreach (var file in Directory.EnumerateFiles(root, "*.cs", SearchOption.AllDirectories))
        {
            var normalized = file.Replace('\\', '/');
            if (normalized.Contains("/obj/", StringComparison.Ordinal) ||
                normalized.Contains("/bin/", StringComparison.Ordinal) ||
                normalized.Contains("/StringCatalog.Tool/", StringComparison.Ordinal) ||
                normalized.Contains("/StringCatalog.Tests/", StringComparison.Ordinal))
            {
                continue;
            }

            yield return file;
        }
    }

    public static (IReadOnlyList<string> Missing, IReadOnlyList<string> Unused) Check(string root, string rootName, Catalog catalog)
    {
        var missing = new List<string>();
        var referenced = new HashSet<string>(StringComparer.Ordinal);
        var text = string.Empty;

        foreach (var file in EnumerateSources(root))
        {
            var content = File.ReadAllText(file);
            text += content;

            foreach (Match match in DynamicLookup.Matches(content))
            {
                var key = match.Groups[1].Value;
                if (!catalog.ByKey.ContainsKey(key))
                {
                    missing.Add($"{Path.GetFileName(file)}: {key}");
                }

                referenced.Add(key);
            }
        }

        var unused = catalog.ByKey.Keys
            .Where(key => !text.Contains($"{rootName}.{key}", StringComparison.Ordinal) && !referenced.Contains(key))
            .OrderBy(key => key, StringComparer.Ordinal)
            .ToList();

        return (missing, unused);
    }
}
