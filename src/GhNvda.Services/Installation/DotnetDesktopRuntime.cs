using System.Globalization;

namespace GhNvda.Services.Installation;

/// <summary>
/// Whether this machine already has a .NET Desktop Runtime the app can run on, and which one.
///
/// The app targets <c>net10.0-windows</c> with WPF, so the runtime it needs is the shared framework
/// <c>Microsoft.WindowsDesktop.App</c>, major version 10. A runtime of another major does not run this app:
/// .NET does not roll forward across major versions, so 8 or 9 is present-but-incompatible, not usable.
///
/// The check reads only what is on the machine. It never calls the network, never runs <c>dotnet --list-runtimes</c>
/// (which needs a host that may not exist), and never changes anything it finds.
/// </summary>
public static class DotnetDesktopRuntime
{
    /// <summary>The shared framework a WPF app on .NET 10 runs on.</summary>
    public const string FrameworkName = "Microsoft.WindowsDesktop.App";

    /// <summary>The major version the app is built for.</summary>
    public const int RequiredMajor = 10;

    /// <summary>The folder under a dotnet root that holds the shared frameworks.</summary>
    public const string SharedFolder = "shared";

    /// <summary>
    /// The roots the app's own host will look in, most specific first: <c>DOTNET_ROOT</c> when it is set,
    /// then the machine-wide install under Program Files.
    ///
    /// A per-user .NET under <c>%LOCALAPPDATA%\Microsoft\dotnet</c> is deliberately not searched. It is a
    /// real installation, but the apphost of a framework-dependent app does not resolve it without
    /// <c>DOTNET_ROOT</c>, so counting it here would install an app that cannot start: the worst outcome
    /// available. If the user's runtime lives there, the install carries its own.
    /// </summary>
    public static IReadOnlyList<string> SearchRoots()
    {
        var roots = new List<string>();

        Add(roots, Environment.GetEnvironmentVariable("DOTNET_ROOT"));
        Add(roots, Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "dotnet"));
        Add(roots, Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "dotnet"));

        return roots;

        static void Add(List<string> into, string? root)
        {
            if (!string.IsNullOrWhiteSpace(root) && !into.Contains(root, StringComparer.OrdinalIgnoreCase))
            {
                into.Add(root);
            }
        }
    }

    /// <summary>
    /// Reads the runtimes that are installed under the machine's dotnet roots. Returns every version found,
    /// newest first, with the root it came from.
    /// </summary>
    public static IReadOnlyList<(Version Version, string Root)> Installed()
    {
        var found = new List<(Version, string)>();

        foreach (var root in SearchRoots())
        {
            var frameworkDirectory = Path.Combine(root, SharedFolder, FrameworkName);

            if (!Directory.Exists(frameworkDirectory))
            {
                continue;
            }

            foreach (var directory in Directory.EnumerateDirectories(frameworkDirectory))
            {
                if (Version.TryParse(Path.GetFileName(directory), out var version))
                {
                    found.Add((version, root));
                }
            }
        }

        return found.OrderByDescending(entry => entry.Item1).ToList();
    }

    /// <summary>
    /// Every shared framework on the machine with the versions installed for it, so a runtimeconfig can be
    /// checked against what is really there instead of against what it asks for. Keys are framework names
    /// such as <c>Microsoft.NETCore.App</c>; the desktop framework is one of them.
    /// </summary>
    public static IReadOnlyDictionary<string, IReadOnlyList<Version>> InstalledFrameworkVersions()
    {
        var found = new Dictionary<string, List<Version>>(StringComparer.Ordinal);

        foreach (var root in SearchRoots())
        {
            var shared = Path.Combine(root, SharedFolder);

            if (!Directory.Exists(shared))
            {
                continue;
            }

            foreach (var framework in Directory.EnumerateDirectories(shared))
            {
                var name = Path.GetFileName(framework);

                if (!found.TryGetValue(name, out var versions))
                {
                    versions = new List<Version>();
                    found[name] = versions;
                }

                foreach (var directory in Directory.EnumerateDirectories(framework))
                {
                    if (Version.TryParse(Path.GetFileName(directory), out var version) && !versions.Contains(version))
                    {
                        versions.Add(version);
                    }
                }
            }
        }

        return found.ToDictionary(
            entry => entry.Key,
            entry => (IReadOnlyList<Version>)entry.Value.OrderByDescending(version => version).ToList(),
            StringComparer.Ordinal);
    }

    /// <summary>
    /// Decides what the machine offers, from the versions found. Pure, so the rule is tested without a
    /// machine that has .NET on it.
    /// </summary>
    public static DesktopRuntime Inspect(IEnumerable<Version> versions)
    {
        ArgumentNullException.ThrowIfNull(versions);

        var all = versions.ToList();
        var usable = all.Where(IsCompatible).OrderByDescending(version => version).FirstOrDefault();

        if (usable is not null)
        {
            return new DesktopRuntime(DesktopRuntimeState.Compatible, usable, null);
        }

        var newest = all.OrderByDescending(version => version).FirstOrDefault();

        return newest is null
            ? new DesktopRuntime(DesktopRuntimeState.Absent, null, null)
            : new DesktopRuntime(DesktopRuntimeState.Incompatible, newest, null);
    }

    /// <summary>Asks the machine.</summary>
    public static DesktopRuntime Detect()
    {
        var installed = Installed();
        var state = Inspect(installed.Select(entry => entry.Version));

        if (state.State == DesktopRuntimeState.Compatible)
        {
            var match = installed.First(entry => IsCompatible(entry.Version) && entry.Version == state.Version);
            return state with { Root = match.Root };
        }

        return state;
    }

    /// <summary>True when this version can run a <c>net10.0-windows</c> WPF app.</summary>
    public static bool IsCompatible(Version version)
    {
        ArgumentNullException.ThrowIfNull(version);
        return version.Major == RequiredMajor;
    }

    /// <summary>The version as GitHub and Windows write it, for the sentence in the window.</summary>
    public static string Format(Version? version) =>
        version is null ? string.Empty : version.ToString(3);
}

/// <summary>What the machine offers, as one of three answers.</summary>
public enum DesktopRuntimeState
{
    /// <summary>No desktop runtime at all.</summary>
    Absent,

    /// <summary>A desktop runtime is installed, but not one this app can run on.</summary>
    Incompatible,

    /// <summary>A desktop runtime this app can run on is installed.</summary>
    Compatible,
}

/// <summary>The answer: the state, the version it refers to, and the dotnet root it was found under.</summary>
public sealed record DesktopRuntime(DesktopRuntimeState State, Version? Version, string? Root);
