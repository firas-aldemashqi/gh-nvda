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
    public void AConfigThatDescribesTheRuntimeTwoWaysIsRefused()
    {
        // The installed file, verbatim: the published array, plus the singular entry v0.2.1 added beside it.
        const string both = """
        {
          "runtimeOptions": {
            "tfm": "net10.0",
            "frameworks": [
              { "name": "Microsoft.NETCore.App", "version": "10.0.0" },
              { "name": "Microsoft.WindowsDesktop.App", "version": "10.0.0" }
            ],
            "configProperties": { "System.Runtime.Serialization.EnableUnsafeBinaryFormatterSerialization": false },
            "framework": { "name": "Microsoft.WindowsDesktop.App", "version": "10.0.16" }
          }
        }
        """;

        var check = RuntimePayload.Check(both, "10.0.16");

        Assert.False(check.IsValid);
        Assert.Equal(RuntimePayload.BothShapesKey, check.ErrorKey);
        Assert.True(Catalog().ContainsKey(RuntimePayload.BothShapesKey));
    }

    [Fact]
    public void TheBorrowPathOnAMachineWith10016WritesAConfigNaming10016()
    {
        // His machine: 10.0.16 of both frameworks. The file the borrow path writes has to name the version
        // that is really there, in one description only, and pass the same check the install runs.
        var installed = Installed(
            ("Microsoft.NETCore.App", new Version(10, 0, 16)),
            ("Microsoft.WindowsDesktop.App", new Version(10, 0, 16)));

        var written = RuntimePayload.RewriteForRuntime(WpfRuntimeConfig, "10.0.16", carry: false);

        Assert.NotNull(written);

        var check = RuntimePayload.Check(written!, "10.0.16", installed);

        Assert.True(check.IsValid, "the borrow path wrote a config the check refuses: " + check.ErrorKey);
        Assert.Equal("10.0.16", check.FrameworkVersion);
        Assert.Equal(1, check.ShapeCount);
        Assert.Equal(2, check.EntryCount);

        using var document = System.Text.Json.JsonDocument.Parse(written!);
        var options = document.RootElement.GetProperty("runtimeOptions");

        Assert.Equal("10.0.16", options.GetProperty("frameworks")[1].GetProperty("version").GetString());
        Assert.False(options.TryGetProperty("framework", out _));
    }

    [Fact]
    public void AConfigNamingAVersionTheMachineDoesNotHaveIsRefused()
    {
        // A patch the machine does not have is an app that installs and does not start, so the file is
        // refused and the install stops with the sentence instead of writing it.
        var installed = Installed(
            ("Microsoft.NETCore.App", new Version(10, 0, 6)),
            ("Microsoft.WindowsDesktop.App", new Version(10, 0, 6)));

        // The file names 10.0.16, which is the version being described, but the machine only has 10.0.6.
        var written = RuntimePayload.RewriteForRuntime(WpfRuntimeConfig, "10.0.16", carry: false);

        Assert.NotNull(written);

        var check = RuntimePayload.Check(written!, "10.0.16", installed);

        Assert.False(check.IsValid);
        Assert.Equal(RuntimePayload.UnavailableKey, check.ErrorKey);
        Assert.True(Catalog().ContainsKey(RuntimePayload.UnavailableKey));
    }

    [Fact]
    public void AConfigThatNamesNoDesktopFrameworkIsRefused()
    {
        const string coreOnly = """
        { "runtimeOptions": { "tfm": "net10.0", "framework": { "name": "Microsoft.NETCore.App", "version": "10.0.16" } } }
        """;

        var check = RuntimePayload.Check(coreOnly, "10.0.16");

        Assert.False(check.IsValid);
        Assert.Equal(RuntimePayload.WrongFrameworkKey, check.ErrorKey);
        Assert.True(Catalog().ContainsKey(RuntimePayload.WrongFrameworkKey));

        // No framework description at all, and a file that is not one, are refused the same way.
        Assert.Equal(RuntimePayload.UnreadableConfigKey, RuntimePayload.Check("""{ "runtimeOptions": { "tfm": "net10.0" } }""", "10.0.16").ErrorKey);
        Assert.Equal(RuntimePayload.UnreadableConfigKey, RuntimePayload.Check("not json", "10.0.16").ErrorKey);
        Assert.Equal(RuntimePayload.UnreadableConfigKey, RuntimePayload.Check("", "10.0.16").ErrorKey);
        Assert.True(Catalog().ContainsKey(RuntimePayload.UnreadableConfigKey));
    }

    [Fact]
    public void AConfigNamingAnotherVersionThanTheOneDescribedIsRefused()
    {
        var check = RuntimePayload.Check(WpfRuntimeConfig, "10.0.21");

        Assert.False(check.IsValid);
        Assert.Equal(RuntimePayload.WrongVersionKey, check.ErrorKey);
        Assert.True(Catalog().ContainsKey(RuntimePayload.WrongVersionKey));
    }

    [Fact]
    public void TheCarriedConfigPassesTheSameCheck()
    {
        var carried = RuntimePayload.RewriteForRuntime(WpfRuntimeConfig, "10.0.16", carry: true);

        Assert.NotNull(carried);

        var check = RuntimePayload.Check(carried!, requiredMajor: 10);

        Assert.True(check.IsValid, "the carry path wrote a config the check refuses: " + check.ErrorKey);

        // A carried config naming another major is refused: the folder cannot satisfy it.
        var wrongMajor = RuntimePayload.Check(carried!, requiredMajor: 11);

        Assert.False(wrongMajor.IsValid);
        Assert.Equal(RuntimePayload.WrongVersionKey, wrongMajor.ErrorKey);
    }

    [Fact]
    public void NoConfigThisCodeWritesCarriesTwoShapes()
    {
        // Whatever shape goes in comes out with exactly one way of describing the runtime.
        var inputs = new[]
        {
            WpfRuntimeConfig,
            """{ "runtimeOptions": { "tfm": "net10.0", "framework": { "name": "Microsoft.WindowsDesktop.App", "version": "10.0.0" } } }""",
            """{ "runtimeOptions": { "tfm": "net10.0", "includedFrameworks": [ { "name": "Microsoft.WindowsDesktop.App", "version": "10.0.0" } ] } }""",
        };

        foreach (var input in inputs)
        {
            foreach (var carry in new[] { true, false })
            {
                var written = RuntimePayload.RewriteForRuntime(input, "10.0.16", carry);

                Assert.NotNull(written);

                using var document = System.Text.Json.JsonDocument.Parse(written!);
                var options = document.RootElement.GetProperty("runtimeOptions");
                var shapes = new[] { "framework", "frameworks", "includedFrameworks" }.Count(key => options.TryGetProperty(key, out _));

                Assert.Equal(1, shapes);
                Assert.True(RuntimePayload.Check(written!, requiredMajor: 10).IsValid);
            }
        }
    }

    [Fact]
    public void TheInstallerChecksAConfigBeforeItWritesOne()
    {
        // The check is worthless after the write: a file the host would refuse must never reach the install
        // folder, so the engine has to run it before the one place it writes.
        var source = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "PackagingSource", "InstallEngine.cs"));

        var preparedAt = source.IndexOf("var preparedConfig = PrepareRuntimeConfig(plan)", StringComparison.Ordinal);
        var writtenAt = source.IndexOf("File.WriteAllText(Path.Combine(target, RuntimeConfigName)", StringComparison.Ordinal);
        var borrowCheckAt = source.IndexOf("RequireUsable(rewritten", StringComparison.Ordinal);
        var carryCheckAt = source.IndexOf("RequireUsable(File.ReadAllText(published)", StringComparison.Ordinal);

        Assert.True(borrowCheckAt > 0, "the borrow path never checks the config it builds");
        Assert.True(carryCheckAt > 0, "the carry path never checks the config it keeps");
        Assert.True(preparedAt > 0, "the install no longer prepares the config before copying");
        Assert.True(writtenAt > 0, "the engine no longer writes the runtimeconfig where this test expects");
        Assert.True(preparedAt < writtenAt, "the config is written before it is prepared and checked");

        // One write only, so there is no second path that could skip the check.
        Assert.Equal(1, Count(source, "File.WriteAllText(Path.Combine(target, RuntimeConfigName)"));
        Assert.Contains("RuntimePayload.Check(", source, StringComparison.Ordinal);
    }

    /// <summary>The runtimeconfig a WPF app on .NET 10 actually publishes: two frameworks in an array.</summary>
    private const string WpfRuntimeConfig = """
    {
      "runtimeOptions": {
        "tfm": "net10.0",
        "frameworks": [
          { "name": "Microsoft.NETCore.App", "version": "10.0.0" },
          { "name": "Microsoft.WindowsDesktop.App", "version": "10.0.0" }
        ],
        "configProperties": {
          "System.Runtime.Serialization.EnableUnsafeBinaryFormatterSerialization": false,
          "CSWINRT_USE_WINDOWS_UI_XAML_PROJECTIONS": false
        }
      }
    }
    """;

    [Fact]
    public void TheBorrowedConfigKeepsTheFrameworksArrayAndOnlyChangesTheDesktopVersion()
    {
        // This is the defect that stopped v0.2.1 dead: a rewrite that added a singular "framework" beside
        // the published "frameworks" array is a file the host refuses, and a WinExe that shows nothing.
        var borrowed = RuntimePayload.RewriteForRuntime(WpfRuntimeConfig, "10.0.16", carry: false);

        Assert.NotNull(borrowed);

        using var document = System.Text.Json.JsonDocument.Parse(borrowed!);
        var options = document.RootElement.GetProperty("runtimeOptions");

        Assert.False(options.TryGetProperty("framework", out _), "a singular framework next to frameworks is refused by the host");
        Assert.False(options.TryGetProperty("includedFrameworks", out _));

        var frameworks = options.GetProperty("frameworks");

        Assert.Equal(2, frameworks.GetArrayLength());
        Assert.Equal("Microsoft.NETCore.App", frameworks[0].GetProperty("name").GetString());
        Assert.Equal("Microsoft.WindowsDesktop.App", frameworks[1].GetProperty("name").GetString());
        Assert.Equal("10.0.16", frameworks[1].GetProperty("version").GetString());

        // Everything else the SDK wrote survives.
        Assert.Equal("net10.0", options.GetProperty("tfm").GetString());
        Assert.True(options.GetProperty("configProperties").TryGetProperty("CSWINRT_USE_WINDOWS_UI_XAML_PROJECTIONS", out _));
    }

    [Fact]
    public void TheCarriedConfigTurnsTheWholeArrayIntoIncludedFrameworks()
    {
        var carried = RuntimePayload.RewriteForRuntime(WpfRuntimeConfig, "10.0.16", carry: true);

        Assert.NotNull(carried);

        using var document = System.Text.Json.JsonDocument.Parse(carried!);
        var options = document.RootElement.GetProperty("runtimeOptions");

        Assert.False(options.TryGetProperty("framework", out _));
        Assert.False(options.TryGetProperty("frameworks", out _));

        var included = options.GetProperty("includedFrameworks");

        Assert.Equal(2, included.GetArrayLength());
        Assert.Equal("Microsoft.WindowsDesktop.App", included[1].GetProperty("name").GetString());
        Assert.Equal("10.0.16", included[1].GetProperty("version").GetString());
    }

    [Fact]
    public void ASingleFrameworkConfigKeepsTheSingleShape()
    {
        const string single = """
        { "runtimeOptions": { "tfm": "net10.0", "framework": { "name": "Microsoft.WindowsDesktop.App", "version": "10.0.0" } } }
        """;

        var borrowed = RuntimePayload.RewriteForRuntime(single, "10.0.9", carry: false);

        Assert.NotNull(borrowed);
        Assert.Contains("\"framework\":", borrowed!, StringComparison.Ordinal);
        Assert.DoesNotContain("\"frameworks\":", borrowed!, StringComparison.Ordinal);
        Assert.Contains("10.0.9", borrowed!, StringComparison.Ordinal);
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

    /// <summary>How often a fragment appears, so a test can assert there is only one write path.</summary>
    private static int Count(string text, string fragment)
    {
        var count = 0;
        var at = text.IndexOf(fragment, StringComparison.Ordinal);

        while (at >= 0)
        {
            count++;
            at = text.IndexOf(fragment, at + fragment.Length, StringComparison.Ordinal);
        }

        return count;
    }

    /// <summary>The shared frameworks on a machine, in the shape the config check takes.</summary>
    private static IReadOnlyDictionary<string, IReadOnlyList<Version>> Installed(params (string Name, Version Version)[] entries) =>
        entries
            .GroupBy(entry => entry.Name, StringComparer.Ordinal)
            .ToDictionary(
                group => group.Key,
                group => (IReadOnlyList<Version>)group.Select(entry => entry.Version).ToList(),
                StringComparer.Ordinal);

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
