using System.IO;
using GhNvda.Services;
using GhNvda.Services.Installation;
using Xunit;

namespace GhNvda.Tests;

/// <summary>
/// Startup has to be observable. A WinExe that throws before its window exists shows nothing at all, so the
/// only way to tell a broken install from a missing runtime is what the app writes down.
///
/// These tests cover the two things that decide whether that works: the marker and failure files, and the
/// facts the diagnostic report states. They also pin the two rules that made v0.2.1 die silently.
/// </summary>
public class StartupDiagnosticsTests
{
    [Fact]
    public void TheMarkerRecordsEveryStageItIsGiven()
    {
        var stage = "test-stage-" + Guid.NewGuid().ToString("N");
        StartupDiagnostics.WriteMarker(stage);

        var path = Path.Combine(AppPaths.LogDirectory, StartupDiagnostics.MarkerFileName);

        Assert.True(File.Exists(path), "the startup marker was not written: " + path);
        Assert.Contains(stage, File.ReadAllText(path), StringComparison.Ordinal);
    }

    [Fact]
    public void AFailureIsWrittenWhereAPersonCanFindIt()
    {
        var path = StartupDiagnostics.WriteFailure(new InvalidOperationException("boom"), "unit-test");

        Assert.NotNull(path);
        var text = File.ReadAllText(path!);

        Assert.Contains("stage: unit-test", text, StringComparison.Ordinal);
        Assert.Contains("boom", text, StringComparison.Ordinal);
        Assert.Contains("windows:", text, StringComparison.Ordinal);
    }

    [Fact]
    public void TheDiagnosticReportSaysWhatIsPresentWhatIsMissingAndWhatWasFound()
    {
        var report = StartupDiagnostics.BuildReport(
            @"C:\Program Files\GhNvda",
            new[] { "10.0.6" },
            "{\"runtimeOptions\":{\"framework\":{\"name\":\"Microsoft.WindowsDesktop.App\",\"version\":\"10.0.6\"}}}",
            dotnetRoot: null);

        Assert.Contains("application folder: C:\\Program Files\\GhNvda", report, StringComparison.Ordinal);
        Assert.Contains("GhNvda.App.exe: MISSING", report, StringComparison.Ordinal);
        Assert.Contains("runtimeconfig:", report, StringComparison.Ordinal);
        Assert.Contains("Microsoft.WindowsDesktop.App", report, StringComparison.Ordinal);
        Assert.Contains("desktop runtimes found on this machine: 10.0.6", report, StringComparison.Ordinal);
        Assert.Contains("verdict: Compatible", report, StringComparison.Ordinal);
        Assert.Contains("DOTNET_ROOT: (not set)", report, StringComparison.Ordinal);
    }

    [Fact]
    public void TheReportSaysSoWhenTheMachineHasNothingUsable()
    {
        var report = StartupDiagnostics.BuildReport(@"C:\x", Array.Empty<string>(), "(missing)", @"C:\dotnet");

        Assert.Contains("desktop runtimes found on this machine: none", report, StringComparison.Ordinal);
        Assert.Contains("verdict: Absent", report, StringComparison.Ordinal);
        Assert.Contains("DOTNET_ROOT: C:\\dotnet", report, StringComparison.Ordinal);
    }

    [Fact]
    public void TheAppWritesTheMarkerBeforeAnythingElseAndHandlesATopLevelFailure()
    {
        var startup = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "AppSource", "App.xaml.cs"));

        // The marker is the first statement of startup, so a process that dies inside our code still leaves it.
        var onStartup = startup.IndexOf("protected override void OnStartup", StringComparison.Ordinal);
        var marker = startup.IndexOf("StartupDiagnostics.WriteMarker(\"startup reached\")", StringComparison.Ordinal);
        var firstRisky = startup.IndexOf("Rtl.Apply();", StringComparison.Ordinal);

        Assert.True(onStartup > 0 && marker > onStartup && marker < firstRisky, "the startup marker must come first");

        // And every way out of a failure ends in a file plus an Arabic message, never in silence.
        Assert.Contains("StartupDiagnostics.WriteFailure", startup, StringComparison.Ordinal);
        Assert.Contains("DispatcherUnhandledException", startup, StringComparison.Ordinal);
        Assert.Contains("AppDomain.CurrentDomain.UnhandledException", startup, StringComparison.Ordinal);
        Assert.Contains("Ar.Error.Startup.Failed.Body", startup, StringComparison.Ordinal);
        Assert.Contains("--diagnose", startup, StringComparison.Ordinal);
    }

    [Fact]
    public void TheInstallerNeverCountsAUserLocalRuntimeTheAppCannotUse()
    {
        // A per-user .NET under %LOCALAPPDATA% is not resolved by the apphost of a framework-dependent app,
        // so counting it would install an app that cannot start. The install carries its own instead.
        var source = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "ServicesSource", "Installation", "DotnetDesktopRuntime.cs"));

        Assert.DoesNotContain("LocalApplicationData", source, StringComparison.Ordinal);
        Assert.Contains("DOTNET_ROOT", source, StringComparison.Ordinal);
    }

    [Fact]
    public void TheCarriedRuntimeIsASelfContainedPublishAndNotASharedFrameworkFolder()
    {
        // v0.2.1 copied only the desktop framework pack, which has no base runtime and no host: the app
        // installed and could not start. The payload now comes from a self-contained publish.
        var script = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "PackagingSource", "make-release.ps1"));

        Assert.Contains("--self-contained true", script, StringComparison.Ordinal);
        Assert.Contains("-o $runtimePayload", script, StringComparison.Ordinal);
        Assert.Contains("GhNvda.App.runtimeconfig.json", script, StringComparison.Ordinal);
        Assert.DoesNotContain("Microsoft.WindowsDesktop.App.Runtime.win-x64", script, StringComparison.Ordinal);
    }

    [Fact]
    public void TheUninstallEntryPointsAtAnInstallerThatIsActuallyThere()
    {
        var engine = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "PackagingSource", "InstallEngine.cs"));

        // The single-file release carries no separate installer, so one is copied into the folder under the
        // fixed setup name, which is exactly the file the uninstall entry names.
        Assert.Contains("Environment.ProcessPath", engine, StringComparison.Ordinal);
        Assert.Contains("added.Add(InstallerPaths.SetupFileName)", engine, StringComparison.Ordinal);
    }
}
