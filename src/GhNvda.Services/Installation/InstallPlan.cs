using System.Text.Json;

namespace GhNvda.Services.Installation;

/// <summary>How the app will get its .NET desktop runtime on this machine.</summary>
public enum RuntimeChoice
{
    /// <summary>Run on the runtime that is already installed, and copy nothing.</summary>
    BorrowSystem,

    /// <summary>Copy the runtime the installer carries into the app's own folder.</summary>
    CarryLocal,
}

/// <summary>
/// What the installer will do about the runtime, and the Arabic sentence that says it.
/// <see cref="MessageKey"/> is a catalog key; the window turns it into text with its arguments, so the
/// decision and the words are decided here, once, and tested without a window.
/// </summary>
public sealed record InstallPlan(RuntimeChoice Choice, string MessageKey, string? RuntimeVersion, IReadOnlyList<object?> MessageArguments)
{
    /// <summary>True when the plan copies the carried runtime into the app folder.</summary>
    public bool CopiesRuntime => Choice == RuntimeChoice.CarryLocal;
}

/// <summary>
/// Decides the runtime question. The rule is the one the user asked for: a compatible runtime that is
/// already on the machine is used and left alone; anything else means the carried runtime is copied into
/// the app's own folder, so nothing machine-wide is ever touched.
/// </summary>
public static class InstallPlanner
{
    /// <summary>Catalog key: the machine already has a usable runtime.</summary>
    public const string BorrowedKey = "Install.Runtime.Borrowed";

    /// <summary>Catalog key: the machine has no desktop runtime at all.</summary>
    public const string AbsentKey = "Install.Runtime.Absent";

    /// <summary>Catalog key: the machine has a desktop runtime, but not one this app can use.</summary>
    public const string IncompatibleKey = "Install.Runtime.Incompatible";

    /// <summary>Catalog key: the runtime has to be copied but the installer carries none.</summary>
    public const string PayloadMissingKey = "Install.Runtime.PayloadMissing";

    /// <summary>The plan for what the machine offers, and whether the installer carries a runtime to fall back on.</summary>
    public static InstallPlan For(DesktopRuntime runtime, bool payloadCarriesRuntime)
    {
        ArgumentNullException.ThrowIfNull(runtime);

        if (runtime.State == DesktopRuntimeState.Compatible)
        {
            var version = DotnetDesktopRuntime.Format(runtime.Version);
            return new InstallPlan(RuntimeChoice.BorrowSystem, BorrowedKey, version, new object?[] { version });
        }

        if (!payloadCarriesRuntime)
        {
            return new InstallPlan(RuntimeChoice.CarryLocal, PayloadMissingKey, null, Array.Empty<object?>());
        }

        if (runtime.State == DesktopRuntimeState.Incompatible)
        {
            var version = DotnetDesktopRuntime.Format(runtime.Version);
            return new InstallPlan(RuntimeChoice.CarryLocal, IncompatibleKey, version, new object?[] { version, DotnetDesktopRuntime.RequiredMajor });
        }

        return new InstallPlan(RuntimeChoice.CarryLocal, AbsentKey, null, new object?[] { DotnetDesktopRuntime.RequiredMajor });
    }

    /// <summary>
    /// The runtimeconfig the app needs when its runtime sits next to it instead of machine-wide: no
    /// framework reference, and the framework the folder carries named as included, at the exact version
    /// that folder holds. The caller must pass the version read from the runtime being copied, never a
    /// constant: the host checks this name and version against the folder, and a wrong patch version is an
    /// app that installs and then refuses to start.
    /// </summary>
    public static string StandaloneRuntimeConfig(string frameworkVersion, string targetFramework = "net10.0")
    {
        RequireVersion(frameworkVersion, nameof(frameworkVersion));

        return """
        {
          "runtimeOptions": {
            "tfm": "TFM",
            "includedFrameworks": [
              {
                "name": "FRAMEWORK",
                "version": "VERSION"
              }
            ],
            "configProperties": {
              "System.GC.Server": false
            }
          }
        }

        """
        .Replace("TFM", targetFramework, StringComparison.Ordinal)
        .Replace("FRAMEWORK", DotnetDesktopRuntime.FrameworkName, StringComparison.Ordinal)
        .Replace("VERSION", frameworkVersion, StringComparison.Ordinal);
    }

    /// <summary>
    /// The runtimeconfig for a machine that already has the runtime: a framework reference at the exact
    /// version that was found on the machine, so the file describes the runtime the app will actually use.
    /// The host rolls forward within the same major if that patch is ever removed.
    /// </summary>
    public static string BorrowedRuntimeConfig(string frameworkVersion, string targetFramework = "net10.0")
    {
        RequireVersion(frameworkVersion, nameof(frameworkVersion));

        return """
        {
          "runtimeOptions": {
            "tfm": "TFM",
            "framework": {
              "name": "FRAMEWORK",
              "version": "VERSION"
            },
            "configProperties": {
              "System.GC.Server": false
            }
          }
        }

        """
        .Replace("TFM", targetFramework, StringComparison.Ordinal)
        .Replace("FRAMEWORK", DotnetDesktopRuntime.FrameworkName, StringComparison.Ordinal)
        .Replace("VERSION", frameworkVersion, StringComparison.Ordinal);
    }

    /// <summary>
    /// A version has to be a real one: three parts, digits only. An empty or invented value would write a
    /// runtimeconfig the host cannot match, which is the defect this guards.
    /// </summary>
    private static void RequireVersion(string version, string name)
    {
        if (!Version.TryParse(version, out var parsed) || parsed.Major <= 0)
        {
            throw new ArgumentException("a runtime version must be a real version, not '" + version + "'", name);
        }
    }
}

/// <summary>
/// What an install added, so an uninstall can remove exactly that and nothing else.
/// Every path is relative to the install folder; a borrowed runtime never appears here, which is why
/// uninstalling leaves it alone.
/// </summary>
public sealed record InstallManifest(bool CarriedRuntime, IReadOnlyList<string> Files)
{
    /// <summary>The file the manifest is written to, inside the install folder.</summary>
    public const string FileName = "install-manifest.json";

    /// <summary>An empty manifest, for an install that added nothing.</summary>
    public static InstallManifest Empty { get; } = new(false, Array.Empty<string>());

    /// <summary>Serializes the manifest. Pure, so a round trip can be tested without a disk.</summary>
    public string Serialize() => JsonSerializer.Serialize(this, Options);

    /// <summary>Reads a manifest back, or null when the text is not one.</summary>
    public static InstallManifest? Deserialize(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        try
        {
            var manifest = JsonSerializer.Deserialize<InstallManifest>(json, Options);

            // A manifest with no file list describes nothing, which is not something to trust.
            return manifest?.Files is null ? null : manifest;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// The files this manifest holds that a new install does not: what installing over an older version
    /// has to delete, so the previous setup exe and a runtime the new install no longer carries do not
    /// stay behind in the folder.
    /// </summary>
    public IReadOnlyList<string> StaleFiles(IReadOnlyList<string> current)
    {
        ArgumentNullException.ThrowIfNull(current);

        var keep = new HashSet<string>(current.Where(file => !string.IsNullOrWhiteSpace(file)), StringComparer.OrdinalIgnoreCase);

        return Files
            .Where(file => !string.IsNullOrWhiteSpace(file) && !keep.Contains(file))
            .ToList();
    }

    /// <summary>
    /// The absolute paths an uninstall removes: the files this install added, in reverse order so a file
    /// inside a folder that was also added goes before the folder. The manifest file itself is included.
    /// </summary>
    public IReadOnlyList<string> RemovalPaths(string installDirectory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(installDirectory);

        var paths = Files
            .Where(file => !string.IsNullOrWhiteSpace(file))
            .Select(file => Path.GetFullPath(Path.Combine(installDirectory, file)))
            .ToList();

        paths.Add(Path.GetFullPath(Path.Combine(installDirectory, FileName)));
        return paths;
    }

    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };
}
