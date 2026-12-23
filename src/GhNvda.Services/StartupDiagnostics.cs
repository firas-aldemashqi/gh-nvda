using System.Globalization;
using System.IO;
using System.Text;
using GhNvda.Services.Installation;

namespace GhNvda.Services;

/// <summary>
/// What the app leaves on disk when it starts, so a silent death is impossible to hide behind.
///
/// A WinExe that throws before its first window shows nothing at all: no console, no dialog, nothing to
/// click. That is what makes "the app will not start" impossible to diagnose from the outside. Two small
/// files fix that:
///
/// <list type="bullet">
/// <item>the marker, written as the first statement of startup and again after each stage, so the file
/// itself says whether the process reached our code at all and how far it got;</item>
/// <item>the failure report, written by the top-level handler, with the exception and the facts a person
/// needs to act on it.</item>
/// </list>
///
/// Both are best effort: a diagnostic that throws would turn a visible failure into an invisible one.
/// </summary>
public static class StartupDiagnostics
{
    /// <summary>The file that records how far startup got.</summary>
    public const string MarkerFileName = "startup-marker.txt";

    /// <summary>The file the top-level handler writes a failure to.</summary>
    public const string FailureFileName = "startup-failure.txt";

    /// <summary>The file <c>--diagnose</c> writes.</summary>
    public const string ReportFileName = "diagnostics.txt";

    /// <summary>Appends one line saying a startup stage was reached. Never throws.</summary>
    public static void WriteMarker(string stage)
    {
        TryAppend(MarkerFileName, DateTimeOffset.Now.ToString("u", CultureInfo.InvariantCulture) + "  " + stage);
    }

    /// <summary>Writes the failure report for a top-level exception. Never throws. Returns the path, or null.</summary>
    public static string? WriteFailure(Exception exception, string stage)
    {
        ArgumentNullException.ThrowIfNull(exception);

        var text = new StringBuilder();
        text.AppendLine("GhNvda failed to start.");
        text.AppendLine("stage: " + stage);
        text.AppendLine("time: " + DateTimeOffset.Now.ToString("u", CultureInfo.InvariantCulture));
        text.AppendLine();
        text.AppendLine("environment:");
        text.AppendLine(EnvironmentReport());
        text.AppendLine();
        text.AppendLine("exception:");
        text.AppendLine(exception.ToString());

        return TryWrite(FailureFileName, text.ToString());
    }

    /// <summary>
    /// The report <c>--diagnose</c> writes: what the app found on disk, without opening a window. Every
    /// fact here is one a person needs to tell a broken install from a missing runtime.
    /// </summary>
    public static string BuildReport(string baseDirectory, IReadOnlyList<string> installedRuntimeVersions, string runtimeConfig, string? dotnetRoot)
    {
        var text = new StringBuilder();

        text.AppendLine("GhNvda diagnostics");
        text.AppendLine("time: " + DateTimeOffset.Now.ToString("u", CultureInfo.InvariantCulture));
        text.AppendLine();
        text.AppendLine("environment:");
        text.AppendLine(EnvironmentReport());
        text.AppendLine("DOTNET_ROOT: " + (string.IsNullOrWhiteSpace(dotnetRoot) ? "(not set)" : dotnetRoot));
        text.AppendLine();
        text.AppendLine("application folder: " + baseDirectory);

        foreach (var name in new[]
                 {
                     "GhNvda.App.exe",
                     "GhNvda.App.dll",
                     "GhNvda.App.deps.json",
                     "GhNvda.App.runtimeconfig.json",
                     "GhNvda.Contracts.dll",
                     "GhNvda.Services.dll",
                     "Microsoft.WindowsDesktop.App.deps.json",
                     "hostfxr.dll",
                 })
        {
            text.AppendLine("  " + name + ": " + (File.Exists(Path.Combine(baseDirectory, name)) ? "present" : "MISSING"));
        }

        text.AppendLine();
        text.AppendLine("runtimeconfig:");
        text.AppendLine(runtimeConfig);
        text.AppendLine();
        text.AppendLine("desktop runtimes found on this machine: " +
                        (installedRuntimeVersions.Count == 0 ? "none" : string.Join(", ", installedRuntimeVersions)));

        var detected = DotnetDesktopRuntime.Inspect(installedRuntimeVersions.Select(version =>
            Version.TryParse(version, out var parsed) ? parsed : new Version(0, 0)));

        text.AppendLine("verdict: " + detected.State +
                        (detected.Version is null ? string.Empty : " " + DotnetDesktopRuntime.Format(detected.Version)));

        return text.ToString();
    }

    /// <summary>The machine facts every report starts with.</summary>
    public static string EnvironmentReport() =>
        "  windows: " + Environment.OSVersion.VersionString + " (build " + Environment.OSVersion.Version.Build + ")" + Environment.NewLine +
        "  runtime: " + Environment.Version + Environment.NewLine +
        "  process: " + (Environment.ProcessPath ?? "(unknown)") + Environment.NewLine +
        "  architecture: " + System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture + Environment.NewLine +
        "  app data: " + AppPaths.LocalAppDataDirectory;

    /// <summary>Writes a whole diagnostic file. Never throws. Returns the path, or null when it could not be written.</summary>
    public static string? TryWrite(string fileName, string text) => TryWriteCore(fileName, text, append: false);

    private static void TryAppend(string fileName, string line) => TryWriteCore(fileName, line, append: true);

    private static string? TryWriteCore(string fileName, string text, bool append)
    {
        try
        {
            Directory.CreateDirectory(AppPaths.LogDirectory);
            var path = Path.Combine(AppPaths.LogDirectory, fileName);

            if (append)
            {
                File.AppendAllText(path, text + Environment.NewLine);
            }
            else
            {
                File.WriteAllText(path, text);
            }

            return path;
        }
        catch (IOException)
        {
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
    }
}
