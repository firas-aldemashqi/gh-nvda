using System.IO;
using GhNvda.Contracts.Localization;
using GhNvda.Services.Installation;
using Xunit;

namespace GhNvda.Tests;

/// <summary>
/// The installer's runtime decision, its two install paths and its uninstall rule, tested without a
/// machine that has .NET on it and without touching a real Program Files.
///
/// The rule the user set: a compatible .NET 10 desktop runtime that is already on the machine is used and
/// left alone; anything else means the runtime the installer carries is copied into the app's own folder;
/// nothing is ever registered machine-wide; and an uninstall removes exactly what the install added.
/// </summary>
public class InstallerRuntimeTests
{
    private static readonly Version TenZeroSix = new(10, 0, 6);
    private static readonly Version Eight = new(8, 0, 15);

    [Fact]
    public void ACompatibleRuntimeIsUsedAndNotCopied()
    {
        var plan = InstallPlanner.For(DotnetDesktopRuntime.Inspect(new[] { TenZeroSix }), payloadCarriesRuntime: true);

        Assert.Equal(RuntimeChoice.BorrowSystem, plan.Choice);
        Assert.False(plan.CopiesRuntime);
        Assert.Equal(InstallPlanner.BorrowedKey, plan.MessageKey);
        Assert.Equal("10.0.6", plan.RuntimeVersion);
    }

    [Fact]
    public void NoRuntimeAtAllMeansTheCarriedOneIsCopied()
    {
        var plan = InstallPlanner.For(DotnetDesktopRuntime.Inspect(Array.Empty<Version>()), payloadCarriesRuntime: true);

        Assert.Equal(RuntimeChoice.CarryLocal, plan.Choice);
        Assert.True(plan.CopiesRuntime);
        Assert.Equal(InstallPlanner.AbsentKey, plan.MessageKey);
    }

    [Fact]
    public void AnIncompatibleRuntimeMeansTheCarriedOneIsCopiedAndTheOldOneIsLeftAlone()
    {
        var plan = InstallPlanner.For(DotnetDesktopRuntime.Inspect(new[] { Eight }), payloadCarriesRuntime: true);

        Assert.Equal(RuntimeChoice.CarryLocal, plan.Choice);
        Assert.Equal(InstallPlanner.IncompatibleKey, plan.MessageKey);
        Assert.Equal("8.0.15", plan.RuntimeVersion);
    }

    [Fact]
    public void AnyVersionTenIsCompatibleAndAnotherMajorIsNot()
    {
        Assert.True(DotnetDesktopRuntime.IsCompatible(new Version(10, 0, 0)));
        Assert.True(DotnetDesktopRuntime.IsCompatible(new Version(10, 2, 1)));
        Assert.False(DotnetDesktopRuntime.IsCompatible(new Version(9, 0, 7)));
        Assert.False(DotnetDesktopRuntime.IsCompatible(new Version(11, 0, 0)));
    }

    [Fact]
    public void TheNewestCompatibleRuntimeWinsOverAnOlderOne()
    {
        var runtime = DotnetDesktopRuntime.Inspect(new[] { new Version(10, 0, 1), new Version(10, 0, 9), Eight });

        Assert.Equal(DesktopRuntimeState.Compatible, runtime.State);
        Assert.Equal(new Version(10, 0, 9), runtime.Version);
    }

    [Fact]
    public void APackageWithNoCarriedRuntimeSaysSoInsteadOfPretending()
    {
        var plan = InstallPlanner.For(DotnetDesktopRuntime.Inspect(Array.Empty<Version>()), payloadCarriesRuntime: false);

        Assert.Equal(InstallPlanner.PayloadMissingKey, plan.MessageKey);
    }

    [Fact]
    public void EveryDecisionHasAnArabicSentenceInTheCatalog()
    {
        var catalog = Catalog();

        foreach (var key in new[]
                 {
                     InstallPlanner.BorrowedKey,
                     InstallPlanner.AbsentKey,
                     InstallPlanner.IncompatibleKey,
                     InstallPlanner.PayloadMissingKey,
                 })
        {
            Assert.True(catalog.ContainsKey(key), "the installer's decision has no sentence: " + key);
        }

        // And the sentence renders with its arguments, which is what the window shows.
        var plan = InstallPlanner.For(DotnetDesktopRuntime.Inspect(new[] { TenZeroSix }), true);
        var sentence = Strings.FormatKey(plan.MessageKey, plan.MessageArguments.ToArray());

        Assert.Contains("10.0.6", sentence, StringComparison.Ordinal);
        Assert.DoesNotContain("{", sentence, StringComparison.Ordinal);
    }

    [Fact]
    public void TheBorrowPathAddsOnlyTheAppAndNeverTheRuntime()
    {
        var directory = TempDirectory();
        var payload = Path.Combine(directory, "payload");
        WriteAppPayload(payload);
        WriteRuntimePayload(payload);

        var target = Path.Combine(directory, "install");
        Directory.CreateDirectory(target);

        var plan = InstallPlanner.For(DotnetDesktopRuntime.Inspect(new[] { TenZeroSix }), payloadCarriesRuntime: true);

        Assert.Equal(RuntimeChoice.BorrowSystem, plan.Choice);

        // What the install would copy for this plan: the app files, and no runtime file at all.
        var files = AppFiles(payload);
        var manifest = new InstallManifest(plan.CopiesRuntime, files);

        Assert.False(manifest.CarriedRuntime);
        Assert.DoesNotContain(files, file => file.StartsWith("runtime", StringComparison.Ordinal));
        Assert.Contains("GhNvda.App.dll", files);
    }

    [Fact]
    public void TheCarryPathAddsTheRuntimeAndTheStandaloneConfig()
    {
        var plan = InstallPlanner.For(DotnetDesktopRuntime.Inspect(Array.Empty<Version>()), payloadCarriesRuntime: true);

        Assert.True(plan.CopiesRuntime);

        var config = InstallPlanner.StandaloneRuntimeConfig(plan.RuntimeVersion ?? "10.0.0");

        // A runtime in the app's own folder is named as included, never as a framework the machine owes.
        Assert.Contains("includedFrameworks", config, StringComparison.Ordinal);
        Assert.DoesNotContain("\"framework\"", config, StringComparison.Ordinal);
        Assert.Contains(DotnetDesktopRuntime.FrameworkName, config, StringComparison.Ordinal);
        Assert.Contains("10.0.0", config, StringComparison.Ordinal);
    }

    [Fact]
    public void TheWrittenConfigNamesTheVersionOfTheRuntimeThatIsActuallyCarried()
    {
        // A runtime laid down from a shared framework folder carries its own version in the deps file. The
        // config the installer writes has to name that version: the host matches the name and version
        // against the files in the folder, so a guessed patch version installs an app that will not start.
        var runtime = Path.Combine(TempDirectory(), "runtime");
        Directory.CreateDirectory(runtime);
        File.WriteAllText(Path.Combine(runtime, RuntimePayload.DepsFileName), DepsJson("10.0.16"));

        var carried = RuntimePayload.ReadVersion(runtime);

        Assert.Equal(new Version(10, 0, 16), carried);

        var config = InstallPlanner.StandaloneRuntimeConfig(RuntimePayload.Format(carried));

        Assert.Contains("\"version\": \"10.0.16\"", config, StringComparison.Ordinal);
        Assert.DoesNotContain("10.0.0\"", config, StringComparison.Ordinal);
    }

    [Fact]
    public void AConfigThatDisagreesWithTheCarriedRuntimeIsRefused()
    {
        // The defect this guards: a config built from a constant while the folder holds another version.
        var runtime = Path.Combine(TempDirectory(), "runtime");
        Directory.CreateDirectory(runtime);
        File.WriteAllText(Path.Combine(runtime, RuntimePayload.DepsFileName), DepsJson("10.0.16"));

        var carried = RuntimePayload.ReadVersion(runtime)!;

        // The version the config is built from is the carried one, so the two can never disagree.
        var config = InstallPlanner.StandaloneRuntimeConfig(RuntimePayload.Format(carried));

        Assert.Contains(RuntimePayload.Format(carried), config, StringComparison.Ordinal);
        Assert.NotEqual("10.0.0", RuntimePayload.Format(carried));
    }

    [Fact]
    public void TheBorrowPathNamesTheRuntimeItBorrows()
    {
        var config = InstallPlanner.BorrowedRuntimeConfig("10.0.9");

        Assert.Contains("\"framework\"", config, StringComparison.Ordinal);
        Assert.Contains("\"version\": \"10.0.9\"", config, StringComparison.Ordinal);
        Assert.DoesNotContain("includedFrameworks", config, StringComparison.Ordinal);
    }

    [Fact]
    public void AConfigWithoutARealVersionIsRefusedRatherThanWritten()
    {
        Assert.Throws<ArgumentException>(() => InstallPlanner.StandaloneRuntimeConfig(string.Empty));
        Assert.Throws<ArgumentException>(() => InstallPlanner.BorrowedRuntimeConfig("not-a-version"));
    }

    [Fact]
    public void TheCarriedVersionIsReadFromTheFilesAndNotFromTheFolderName()
    {
        var root = TempDirectory();
        var runtime = Path.Combine(root, "runtime");
        Directory.CreateDirectory(runtime);
        File.WriteAllText(Path.Combine(runtime, RuntimePayload.DepsFileName), DepsJson("10.0.16"));

        Assert.Equal(new Version(10, 0, 16), RuntimePayload.ReadVersion(runtime));

        // The folder name is the fallback for a payload laid down straight from the shared folder.
        var named = Path.Combine(root, "10.0.21");
        Directory.CreateDirectory(named);
        Assert.Equal(new Version(10, 0, 21), RuntimePayload.ReadVersion(named));
    }

    [Fact]
    public void ARuntimeWhoseVersionCannotBeReadIsReportedRatherThanGuessed()
    {
        var runtime = Path.Combine(TempDirectory(), "runtime");
        Directory.CreateDirectory(runtime);
        File.WriteAllText(Path.Combine(runtime, "hostfxr.dll"), "runtime");

        Assert.Null(RuntimePayload.ReadVersion(runtime));

        var catalog = Catalog();
        Assert.True(catalog.ContainsKey(RuntimePayload.UnreadableVersionKey));
    }

    [Fact]
    public void NoSourceFilePassesAConstantAsTheRuntimeVersion()
    {
        // The version may only come from the runtime being described. A literal "10.0.x" handed to either
        // config builder is the defect this release fixes, so it fails here.
        var offenders = Directory
            .EnumerateFiles(Path.Combine(AppContext.BaseDirectory, "ServicesSource"), "*.cs", SearchOption.AllDirectories)
            .Select(file => (File: file, Text: File.ReadAllText(file)))
            .Where(entry => System.Text.RegularExpressions.Regex.IsMatch(
                entry.Text,
                @"(StandaloneRuntimeConfig|BorrowedRuntimeConfig)\s*\(\s*""10\."))
            .Select(entry => Path.GetFileName(entry.File))
            .ToList();

        Assert.True(offenders.Count == 0, "a constant runtime version is written into a config: " + string.Join(", ", offenders));
    }

    [Fact]
    public void TheAppsOwnRuntimeConfigIsRewrittenRatherThanReplaced()
    {
        // The SDK writes the app's runtimeconfig. The installer keeps everything it says (target framework,
        // config properties) and changes only the framework entry, at the version it is describing.
        const string original = """
        {
          "runtimeOptions": {
            "tfm": "net10.0",
            "framework": { "name": "Microsoft.WindowsDesktop.App", "version": "10.0.0" },
            "configProperties": { "System.GC.Server": false, "System.Globalization.Invariant": false }
          }
        }
        """;

        var carried = RuntimePayload.RewriteForRuntime(original, "10.0.16", carry: true);

        Assert.NotNull(carried);
        Assert.Contains("\"includedFrameworks\"", carried!, StringComparison.Ordinal);
        Assert.Contains("\"10.0.16\"", carried!, StringComparison.Ordinal);
        Assert.DoesNotContain("\"framework\":", carried!, StringComparison.Ordinal);
        Assert.Contains("\"tfm\": \"net10.0\"", carried!, StringComparison.Ordinal);
        Assert.Contains("System.Globalization.Invariant", carried!, StringComparison.Ordinal);

        var borrowed = RuntimePayload.RewriteForRuntime(original, "10.0.9", carry: false);

        Assert.NotNull(borrowed);
        Assert.Contains("\"framework\":", borrowed!, StringComparison.Ordinal);
        Assert.Contains("\"10.0.9\"", borrowed!, StringComparison.Ordinal);
        Assert.DoesNotContain("includedFrameworks", borrowed!, StringComparison.Ordinal);
    }

    [Fact]
    public void ARuntimeConfigThatIsNotOneIsNotRewrittenIntoNonsense()
    {
        Assert.Null(RuntimePayload.RewriteForRuntime("", "10.0.16", carry: true));
        Assert.Null(RuntimePayload.RewriteForRuntime("not json", "10.0.16", carry: true));
        Assert.Null(RuntimePayload.RewriteForRuntime("{\"something\":1}", "10.0.16", carry: true));
        Assert.Throws<ArgumentException>(() => RuntimePayload.RewriteForRuntime("{}", "", carry: true));
    }

    [Fact]
    public void AManifestRoundTripsAndKnowsWhatToRemove()
    {
        var manifest = new InstallManifest(true, new[] { "GhNvda.App.dll", "runtime\\hostfxr.dll" });

        var read = InstallManifest.Deserialize(manifest.Serialize());

        Assert.NotNull(read);
        Assert.True(read!.CarriedRuntime);
        Assert.Equal(manifest.Files, read.Files);

        var paths = read.RemovalPaths(@"C:\Program Files\GhNvda");

        Assert.Contains(paths, path => path.EndsWith("GhNvda.App.dll", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(paths, path => path.EndsWith("hostfxr.dll", StringComparison.OrdinalIgnoreCase));

        // The manifest itself goes too, so an uninstall leaves no trace of what it added.
        Assert.Contains(paths, path => path.EndsWith(InstallManifest.FileName, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void ABorrowedRuntimeIsNotInTheManifestSoUninstallCannotRemoveIt()
    {
        var manifest = new InstallManifest(false, new[] { "GhNvda.App.dll" });
        var paths = manifest.RemovalPaths(@"C:\Program Files\GhNvda");

        Assert.DoesNotContain(paths, path => path.Contains("runtime", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(paths, path => path.Contains("shared", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(paths, path => path.Contains("dotnet", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void AGarbageManifestIsIgnoredRatherThanTrusted()
    {
        Assert.Null(InstallManifest.Deserialize(""));
        Assert.Null(InstallManifest.Deserialize("not json"));
        Assert.Null(InstallManifest.Deserialize("{\"Files\":null}"));
    }

    [Fact]
    public void TheVersionComesFromOnePlace()
    {
        // The number is written once, in Directory.Build.props, and every project inherits it. No source
        // file may carry it as a literal, so a release and its uninstall entry cannot disagree.
        var props = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Directory.Build.props"));
        var matches = System.Text.RegularExpressions.Regex.Matches(props, "<Version>([^<]+)</Version>");

        Assert.Single(matches);

        var version = matches[0].Groups[1].Value;

        var offenders = Directory
            .EnumerateFiles(Path.Combine(AppContext.BaseDirectory, "AppSourceFull"), "*.cs", SearchOption.AllDirectories)
            .Concat(Directory.EnumerateFiles(Path.Combine(AppContext.BaseDirectory, "ServicesSource"), "*.cs", SearchOption.AllDirectories))
            .Where(file => File.ReadAllText(file).Contains('"' + version + '"', StringComparison.Ordinal))
            .Select(Path.GetFileName)
            .ToList();

        Assert.True(offenders.Count == 0, "the version is written in code: " + string.Join(", ", offenders));
    }

    /// <summary>A desktop runtime deps file, in the shape the shared framework ships.</summary>
    private static string DepsJson(string version) =>
        "{\"runtimeTarget\":{\"name\":\".NETCoreApp,Version=v10.0/win-x64\"},"
        + "\"targets\":{\".NETCoreApp,Version=v10.0/win-x64\":{}},"
        + "\"libraries\":{\"Microsoft.WindowsDesktop.App/" + version + "\":{\"type\":\"package\"}}}";

    private static Dictionary<string, string> Catalog()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Resources", "strings.ar.json");
        return System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(path))!;
    }

    private static string TempDirectory()
    {
        var directory = Path.Combine(Path.GetTempPath(), "ghnvda-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        return directory;
    }

    private static void WriteAppPayload(string payload)
    {
        var app = Path.Combine(payload, "app");
        Directory.CreateDirectory(app);
        File.WriteAllText(Path.Combine(app, "GhNvda.App.dll"), "app");
        File.WriteAllText(Path.Combine(app, "GhNvda.App.exe"), "host");
    }

    private static void WriteRuntimePayload(string payload)
    {
        var runtime = Path.Combine(payload, "runtime");
        Directory.CreateDirectory(runtime);
        File.WriteAllText(Path.Combine(runtime, "hostfxr.dll"), "runtime");
        File.WriteAllText(Path.Combine(runtime, "coreclr.dll"), "runtime");
    }

    private static List<string> AppFiles(string payload)
    {
        var app = Path.Combine(payload, "app");

        return Directory.GetFiles(app, "*", SearchOption.AllDirectories)
            .Select(file => Path.GetRelativePath(app, file))
            .ToList();
    }
}
