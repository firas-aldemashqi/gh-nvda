using System.IO;
using System.Text.Json;
using GhNvda.Contracts.Localization;
using Xunit;

namespace GhNvda.Tests;

/// <summary>
/// Holds the app's direction in place. WPF takes the paragraph base direction of every text run from
/// <c>FlowDirection</c>, and a left-to-right base orders the parts of a mixed Arabic sentence left to
/// right: the Arabic reads reversed and the navigation sits on the left. That is a whole-app defect and
/// it is invisible to a compiler, so it is pinned here: every window and screen root must declare the
/// direction and the language itself, nothing may declare the wrong one, and the values that cross
/// between Arabic and Latin must be isolated.
/// </summary>
public class DirectionTests
{
    [Fact]
    public void EveryWindowAndScreenRootDeclaresItsDirectionAndLanguage()
    {
        var roots = RootTags();
        Assert.NotEmpty(roots);

        var offenders = new List<string>();

        foreach (var (file, tag) in roots)
        {
            if (!tag.Contains("FlowDirection=\"RightToLeft\"", StringComparison.Ordinal))
            {
                offenders.Add(file + " does not set FlowDirection=\"RightToLeft\"");
            }

            if (!tag.Contains("Language=\"ar-SY\"", StringComparison.Ordinal))
            {
                offenders.Add(file + " does not set Language=\"ar-SY\"");
            }
        }

        Assert.True(offenders.Count == 0, string.Join(" | ", offenders));
    }

    [Fact]
    public void NoXamlFileAsksForALeftToRightLayout()
    {
        var offenders = XamlFiles()
            .Where(file => File.ReadAllText(file).Contains("FlowDirection=\"LeftToRight\"", StringComparison.Ordinal))
            .Select(Path.GetFileName)
            .ToList();

        Assert.True(offenders.Count == 0, "LeftToRight in: " + string.Join(", ", offenders));
    }

    [Fact]
    public void TheAppSetsTheLanguageAndCultureBeforeAnyWindowExists()
    {
        var startup = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "AppSource", "App.xaml.cs"));

        Assert.Contains("Rtl.Apply();", startup, StringComparison.Ordinal);

        // The call has to come before the first window is created, or the text engine keeps en-US.
        var apply = startup.IndexOf("Rtl.Apply();", StringComparison.Ordinal);
        var window = startup.IndexOf("new MainWindow()", StringComparison.Ordinal);

        Assert.True(window > apply, "Rtl.Apply() must run before the main window is created");
    }

    [Fact]
    public void EveryWindowTheCodeCreatesGoesThroughTheOneDirectionHelper()
    {
        foreach (var name in new[] { "ConfirmDialog.cs", "ErrorDialog.cs" })
        {
            var source = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "AppSource", name));

            Assert.Contains("Rtl.Apply(window);", source, StringComparison.Ordinal);
            Assert.DoesNotContain("FlowDirection = FlowDirection.RightToLeft", source, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void TheAppAndTheContractsAgreeOnOneDirectionAndOneLanguage()
    {
        Assert.Equal("RightToLeft", Bidi.FlowDirection);
        Assert.Equal("ar-SY", Bidi.UiLanguage);
        Assert.Equal("ar-SY", ArabicFormat.Culture.Name);
        Assert.Equal("ar-SY", ArabicFormat.Culture.TextInfo.CultureName);
    }

    [Fact]
    public void IsolateKeepsALatinValueInItsOwnOrderAndChangesNoCharacterOfIt()
    {
        const string value = "octocat/hello-world";

        var isolated = Bidi.Isolate(value);

        Assert.Equal(Bidi.LeftToRightIsolate + value + Bidi.PopDirectionalIsolate, isolated);
        Assert.Equal(value, Bidi.Strip(isolated));
        Assert.True(Bidi.HasControls(isolated));
        Assert.False(Bidi.HasControls(value));
    }

    [Fact]
    public void AMissingValueNeverLeavesAStrayControlCharacter()
    {
        Assert.Equal(string.Empty, Bidi.Isolate(null));
        Assert.Equal(string.Empty, Bidi.Isolate(string.Empty));
        Assert.Equal(string.Empty, Bidi.Isolate("   "));
        Assert.False(Bidi.HasControls(Bidi.Isolate(null)));
    }

    [Fact]
    public void EverySentenceThatCarriesALatinValueIsolatesIt()
    {
        var repository = RepositoryTextLine();

        Assert.Contains(Bidi.LeftToRightIsolate.ToString(), repository, StringComparison.Ordinal);
        Assert.Equal(Bidi.PopDirectionalIsolate, repository[^1]);
    }

    [Fact]
    public void EveryScreenPublishesTheRegionsItsReportMeasures()
    {
        // The shell reports five regions and the sign-in screen reports its form and its status pane.
        // These are the names the capture step looks for; renaming one without updating the check, or
        // dropping the region from the screen, fails here.
        var shell = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "AppXaml", "Shell", "ShellView.xaml"));
        var signIn = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "AppXaml", "Screens", "SignIn", "SignInView.xaml"));

        foreach (var name in new[] { "TopBarRegion", "SidebarRegion", "ListRegion", "DetailRegion", "StatusBarRegion" })
        {
            Assert.Contains("x:Name=\"" + name + "\"", shell, StringComparison.Ordinal);
        }

        Assert.Contains("x:Name=\"SignInRegion\"", signIn, StringComparison.Ordinal);
        Assert.Contains("x:Name=\"StatusPane\"", signIn, StringComparison.Ordinal);
    }

    [Fact]
    public void TheSignInScreenReportsBothOfItsRegions()
    {
        var source = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "AppSource", "SignInView.xaml.cs"));

        Assert.Contains("ILayoutRegions", source, StringComparison.Ordinal);
        Assert.Contains("new LayoutRegion(\"SignInRegion\", SignInRegion)", source, StringComparison.Ordinal);
        Assert.Contains("new LayoutRegion(\"StatusRegion\", StatusPane)", source, StringComparison.Ordinal);
    }

    [Fact]
    public void TheCatalogItselfHoldsNoBidiControlCharacters()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Resources", "strings.ar.json");
        var catalog = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(path))!;

        var offenders = catalog.Where(pair => Bidi.HasControls(pair.Value)).Select(pair => pair.Key).ToList();

        Assert.True(offenders.Count == 0, "bidi characters in the catalog: " + string.Join(", ", offenders));
    }

    private static string RepositoryTextLine()
    {
        var when = new DateTimeOffset(2026, 12, 22, 19, 40, 0, TimeSpan.FromHours(3));
        var summary = new GhNvda.Contracts.Models.RepositorySummary(99, "octocat", "hello-world", null, false, "main", "C#", 3, when);

        return GhNvda.Services.Repositories.RepositoryText.Describe(summary);
    }

    /// <summary>Every XAML file next to the tests, with the start tag of its root element.</summary>
    private static IReadOnlyList<(string File, string Tag)> RootTags()
    {
        var roots = new List<(string, string)>();

        foreach (var path in XamlFiles())
        {
            var text = File.ReadAllText(path);
            var start = text.IndexOf('<');

            if (start < 0)
            {
                continue;
            }

            var end = text.IndexOf('>', start);

            if (end < 0)
            {
                continue;
            }

            var tag = text[start..(end + 1)];

            // Only a Window or a UserControl is a root a person looks at; the Application resource
            // dictionary has no direction of its own.
            if (!tag.StartsWith("<Window", StringComparison.Ordinal) && !tag.StartsWith("<UserControl", StringComparison.Ordinal))
            {
                continue;
            }

            roots.Add((Path.GetFileName(path), tag));
        }

        return roots;
    }

    private static IEnumerable<string> XamlFiles()
    {
        var baseDirectory = AppContext.BaseDirectory;

        foreach (var folder in new[] { "AppXaml", "InstallerXaml" })
        {
            var directory = Path.Combine(baseDirectory, folder);

            if (!Directory.Exists(directory))
            {
                continue;
            }

            foreach (var file in Directory.EnumerateFiles(directory, "*.xaml", SearchOption.AllDirectories))
            {
                yield return file;
            }
        }
    }
}
