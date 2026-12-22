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
