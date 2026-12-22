using System.IO;
using System.Reflection;
using System.Text.Json;
using GhNvda.Contracts.Localization;
using Xunit;

namespace GhNvda.Tests;

/// <summary>
/// Proves that the catalog file and the generated constants agree.
/// The generated class carries values, so the key set is checked through ArKeys.All, and the values are
/// checked against the catalog's values. A key in the catalog that nobody generated fails here.
/// </summary>
public class StringCatalogTests
{
    [Fact]
    public void TheKeySetIsTheCatalogKeySet()
    {
        var catalog = LoadCatalog();
        var generated = new HashSet<string>(ArKeys.All, StringComparer.Ordinal);

        var missingInCode = catalog.Keys.Where(key => !generated.Contains(key)).OrderBy(key => key).ToList();
        var missingInCatalog = ArKeys.All.Where(key => !catalog.ContainsKey(key)).OrderBy(key => key).ToList();

        Assert.True(missingInCode.Count == 0, "Catalog keys with no generated constant: " + string.Join(", ", missingInCode));
        Assert.True(missingInCatalog.Count == 0, "Generated keys with no catalog entry: " + string.Join(", ", missingInCatalog));
    }

    [Fact]
    public void EveryCatalogKeyResolvesToItsValue()
    {
        var catalog = LoadCatalog();

        foreach (var pair in catalog)
        {
            Assert.Equal(pair.Value, Strings.Get(pair.Key));
        }
    }

    [Fact]
    public void EveryConstantValueComesFromTheCatalog()
    {
        var catalog = LoadCatalog();
        var values = new HashSet<string>(catalog.Values, StringComparer.Ordinal);

        var strays = ConstantValues().Where(value => !values.Contains(value)).Distinct().OrderBy(value => value).ToList();

        Assert.True(strays.Count == 0, "Generated constants whose text is not in the catalog: " + string.Join(" | ", strays));
    }

    [Fact]
    public void NoValueUsesArabicIndicDigitsOrExclamationMarks()
    {
        var offenders = new List<string>();

        foreach (var pair in LoadCatalog())
        {
            foreach (var character in pair.Value)
            {
                if ((character >= '\u0660' && character <= '\u0669') || (character >= '\u06F0' && character <= '\u06F9'))
                {
                    offenders.Add(pair.Key + " (Arabic-Indic digit)");
                    break;
                }
            }

            if (pair.Value.Contains('!', StringComparison.Ordinal))
            {
                offenders.Add(pair.Key + " (exclamation mark)");
            }
        }

        Assert.True(offenders.Count == 0, string.Join(", ", offenders));
    }

    [Fact]
    public void EveryLogMessageKeyExistsInTheCatalog()
    {
        var catalog = LoadCatalog();
        var keys = typeof(LogMessages)
            .GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(field => field.IsLiteral && field.FieldType == typeof(string))
            .Select(field => (string)field.GetRawConstantValue()!)
            .ToList();

        Assert.NotEmpty(keys);

        foreach (var key in keys)
        {
            Assert.True(catalog.ContainsKey(key), "Log message key missing from the catalog: " + key);
        }
    }

    private static Dictionary<string, string> LoadCatalog()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Resources", "strings.ar.json");

        if (!File.Exists(path))
        {
            throw new InvalidOperationException("The catalog was not copied next to the tests: " + path);
        }

        return JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(path))
            ?? throw new InvalidOperationException("The catalog file is empty: " + path);
    }

    private static IEnumerable<string> ConstantValues()
    {
        var assembly = typeof(Ar).Assembly;
        const string root = "GhNvda.Contracts.Localization.Ar";

        return assembly.GetTypes()
            .Where(type => type.FullName is { } name && (name == root || name.StartsWith(root + "+", StringComparison.Ordinal)))
            .SelectMany(type => type.GetFields(BindingFlags.Public | BindingFlags.Static))
            .Where(field => field.IsLiteral && field.FieldType == typeof(string))
            .Select(field => (string)field.GetRawConstantValue()!);
    }
}
