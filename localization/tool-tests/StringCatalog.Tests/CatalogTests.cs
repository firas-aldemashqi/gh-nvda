using GhClient.Localization;
using StringCatalog;
using Xunit;

namespace StringCatalog.Tests;

public sealed class CatalogTests
{
    private static readonly string CatalogPath =
        Path.Combine(AppContext.BaseDirectory, "Resources", "strings.ar.json");

    private static readonly string GlossaryPath =
        Path.Combine(AppContext.BaseDirectory, "Resources", "glossary.ar.json");

    [Fact]
    public void Catalog_is_valid()
    {
        var catalog = Catalog.Load(CatalogPath);
        var errors = catalog.Validate(Glossary.Load(GlossaryPath)).ToList();
        Assert.Empty(errors);
    }

    [Fact]
    public void Every_key_reaches_the_generated_map()
    {
        var catalog = Catalog.Load(CatalogPath);
        Assert.Equal(catalog.Entries.Count, ArKeys.All.Length);
        Assert.Equal(catalog.Entries.Count, ArKeys.Map.Count);

        foreach (var entry in catalog.Entries)
        {
            Assert.True(ArKeys.Map.TryGetValue(entry.Key, out var value), entry.Key);
            Assert.Equal(entry.Value, value);
        }
    }

    [Fact]
    public void No_string_uses_Arabic_Indic_digits()
    {
        var catalog = Catalog.Load(CatalogPath);
        foreach (var entry in catalog.Entries)
        {
            Assert.False(entry.Value.Any(Catalog.IsArabicIndicDigit), entry.Key);
        }
    }

    [Fact]
    public void Unknown_key_throws_instead_of_falling_back()
    {
        Assert.Throws<MissingStringException>(() => Strings.Get("No.Such.Key"));
        Assert.Throws<MissingStringException>(() => Strings.Format("No.Such.Key", 1));
    }

    [Fact]
    public void Formatting_keeps_Latin_digits()
    {
        var text = Strings.Format(Ar.Progress.Download.Status, 3, 10, 30);
        Assert.True(text.Contains("3", StringComparison.Ordinal), text);
        Assert.True(text.Contains("30", StringComparison.Ordinal), text);
        Assert.False(text.Contains("٣", StringComparison.Ordinal), text);
    }

    [Fact]
    public void Generated_constants_match_the_catalog()
    {
        Assert.Equal("عميل GitHub", Ar.App.Title);
        Assert.Equal("المستودعات", Ar.Nav.Repositories);
        Assert.Equal("طلب دمج", Ar.Nav.PullRequests);
    }
}
