using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace GhNvda.Services.Installation;

/// <summary>
/// Reads the version of the desktop runtime an installer carries, from the files themselves.
///
/// The version has to come from the runtime that is actually in the payload, never from a constant and
/// never from whatever happens to be installed on the machine that builds the release. A self-contained
/// layout is checked by the host against the folder's own deps file: name the wrong patch version in the
/// runtimeconfig and the app installs and then refuses to start, which is worse than not installing at all.
///
/// The deps file is the authority: <c>Microsoft.WindowsDesktop.App.deps.json</c> lists the framework as a
/// library with its version. The folder name is the fallback, because a runtime laid down from
/// <c>shared\\Microsoft.WindowsDesktop.App\\&lt;version&gt;</c> carries it.
/// </summary>
public static class RuntimePayload
{
    /// <summary>The deps file the desktop runtime ships, relative to the runtime folder.</summary>
    public const string DepsFileName = "Microsoft.WindowsDesktop.App.deps.json";

    /// <summary>Catalog key for a carried runtime whose version cannot be read.</summary>
    public const string UnreadableVersionKey = "Install.Runtime.UnreadableVersion";

    /// <summary>The runtime version carried in a folder, or null when it cannot be read.</summary>
    public static Version? ReadVersion(string runtimeDirectory)
    {
        if (string.IsNullOrWhiteSpace(runtimeDirectory) || !Directory.Exists(runtimeDirectory))
        {
            return null;
        }

        var deps = Path.Combine(runtimeDirectory, DepsFileName);

        if (File.Exists(deps))
        {
            var fromDeps = ReadVersionFromDeps(File.ReadAllText(deps));

            if (fromDeps is not null)
            {
                return fromDeps;
            }
        }

        return ReadVersionFromFolderName(runtimeDirectory);
    }

    /// <summary>
    /// The version named in a runtime deps file: the highest library entry whose name is the desktop
    /// framework. Null when the file names none, so the caller can fall back or refuse.
    /// </summary>
    public static Version? ReadVersionFromDeps(string depsJson)
    {
        if (string.IsNullOrWhiteSpace(depsJson))
        {
            return null;
        }

        try
        {
            using var document = JsonDocument.Parse(depsJson);

            if (!document.RootElement.TryGetProperty("libraries", out var libraries) || libraries.ValueKind != JsonValueKind.Object)
            {
                return null;
            }

            Version? best = null;

            foreach (var library in libraries.EnumerateObject())
            {
                var separator = library.Name.LastIndexOf('/');

                if (separator <= 0)
                {
                    continue;
                }

                var name = library.Name[..separator];
                var versionText = library.Name[(separator + 1)..];

                if (!string.Equals(name, DotnetDesktopRuntime.FrameworkName, StringComparison.Ordinal))
                {
                    continue;
                }

                if (Version.TryParse(versionText, out var version) && (best is null || version > best))
                {
                    best = version;
                }
            }

            return best;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// The version a runtime folder is named after, for a payload laid down straight from
    /// <c>shared\\Microsoft.WindowsDesktop.App\\&lt;version&gt;</c>.
    /// </summary>
    public static Version? ReadVersionFromFolderName(string runtimeDirectory)
    {
        var name = new DirectoryInfo(runtimeDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)).Name;

        return Version.TryParse(name, out var version) ? version : null;
    }

    /// <summary>
    /// Rewrites the app's own runtimeconfig for the runtime that will actually be used, keeping everything
    /// the SDK wrote: the target framework, the config properties, and every framework entry.
    ///
    /// A WPF app on .NET 10 does not publish a single <c>framework</c>: it publishes
    /// <c>frameworks</c>, an array with <c>Microsoft.NETCore.App</c> and <c>Microsoft.WindowsDesktop.App</c>.
    /// A rewrite that adds a singular <c>framework</c> next to that array produces a file the host refuses
    /// outright ("Both 'framework' and 'frameworks' properties are present"), and a WinExe that exits before
    /// its window with nothing on screen. So the shape is read, not assumed, and only the desktop entry's
    /// version changes.
    ///
    /// <paramref name="carry"/> true means the runtime sits in the app's folder, so the entries become
    /// <c>includedFrameworks</c>; false keeps them a framework reference for the runtime on the machine.
    /// Returns null when the text is not a runtimeconfig this can rewrite.
    /// </summary>
    public static string? RewriteForRuntime(string runtimeConfigJson, string frameworkVersion, bool carry)
    {
        RequireVersion(frameworkVersion);

        if (string.IsNullOrWhiteSpace(runtimeConfigJson))
        {
            return null;
        }

        try
        {
            if (JsonNode.Parse(runtimeConfigJson) is not JsonObject root
                || root["runtimeOptions"] is not JsonObject options)
            {
                return null;
            }

            var entries = FrameworkEntries(options);

            if (entries.Count == 0)
            {
                return null;
            }

            var rewritten = new JsonArray();

            foreach (var entry in entries)
            {
                var name = entry["name"]?.GetValue<string>() ?? string.Empty;
                var version = string.Equals(name, DotnetDesktopRuntime.FrameworkName, StringComparison.Ordinal)
                    ? frameworkVersion
                    : entry["version"]?.GetValue<string>() ?? frameworkVersion;

                rewritten.Add(new JsonObject
                {
                    ["name"] = name,
                    ["version"] = version,
                });
            }

            // Exactly one of the three shapes may be present, or the host refuses the file.
            options.Remove("framework");
            options.Remove("frameworks");
            options.Remove("includedFrameworks");

            if (carry)
            {
                options["includedFrameworks"] = rewritten;
            }
            else if (rewritten.Count == 1)
            {
                options["framework"] = rewritten[0]!.DeepClone();
            }
            else
            {
                options["frameworks"] = rewritten;
            }

            return root.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
        }
        catch (JsonException)
        {
            return null;
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }

    /// <summary>Catalog key: a config that describes the runtime in more than one way.</summary>
    public const string BothShapesKey = "Install.Runtime.ConfigBothShapes";

    /// <summary>Catalog key: a config this code cannot read at all.</summary>
    public const string UnreadableConfigKey = "Install.Runtime.ConfigUnreadable";

    /// <summary>Catalog key: a config that never names the desktop framework the app draws its windows with.</summary>
    public const string WrongFrameworkKey = "Install.Runtime.ConfigWrongFramework";

    /// <summary>Catalog key: a config naming a version other than the one being described.</summary>
    public const string WrongVersionKey = "Install.Runtime.ConfigWrongVersion";

    /// <summary>Catalog key: a config naming a framework version the machine does not have.</summary>
    public const string UnavailableKey = "Install.Runtime.ConfigNotAvailable";

    /// <summary>
    /// Checks a runtimeconfig against the schema the host enforces, before anything is written with it.
    ///
    /// The host accepts exactly one way of describing the runtime per file. A file with both a singular
    /// <c>framework</c> and a plural <c>frameworks</c> is refused outright, and a WinExe that is refused
    /// exits before its first window: the app installs and never appears. So the written file is parsed
    /// back here and every condition the host applies is asserted, and a file that fails is never written.
    ///
    /// <paramref name="expectedVersion"/> is the version the file is meant to describe: when it is given,
    /// the desktop entry has to name exactly that. <paramref name="installed"/> maps framework names to the
    /// versions on the machine; when it is given, every entry has to be satisfiable by one of them.
    /// <paramref name="requiredMajor"/> is used instead when there is no single expected version, as for a
    /// self-contained layout, where the folder decides.
    /// </summary>
    public static RuntimeConfigCheck Check(
        string? runtimeConfigJson,
        string? expectedVersion = null,
        IReadOnlyDictionary<string, IReadOnlyList<Version>>? installed = null,
        int? requiredMajor = null)
    {
        if (string.IsNullOrWhiteSpace(runtimeConfigJson))
        {
            return RuntimeConfigCheck.Fail(UnreadableConfigKey);
        }

        JsonObject options;

        try
        {
            if (JsonNode.Parse(runtimeConfigJson) is not JsonObject root
                || root["runtimeOptions"] is not JsonObject runtimeOptions)
            {
                return RuntimeConfigCheck.Fail(UnreadableConfigKey);
            }

            options = runtimeOptions;
        }
        catch (JsonException)
        {
            return RuntimeConfigCheck.Fail(UnreadableConfigKey);
        }

        var shapes = new[] { "framework", "frameworks", "includedFrameworks" }
            .Count(key => options[key] is not null);

        if (shapes > 1)
        {
            return RuntimeConfigCheck.Fail(BothShapesKey);
        }

        if (shapes == 0)
        {
            return RuntimeConfigCheck.Fail(UnreadableConfigKey);
        }

        var entries = FrameworkEntries(options);

        if (entries.Count == 0)
        {
            return RuntimeConfigCheck.Fail(UnreadableConfigKey);
        }

        var described = new List<(string Name, Version Version)>(entries.Count);

        foreach (var entry in entries)
        {
            var name = entry["name"]?.GetValue<string>();
            var versionText = entry["version"]?.GetValue<string>();

            if (string.IsNullOrWhiteSpace(name)
                || string.IsNullOrWhiteSpace(versionText)
                || !Version.TryParse(versionText, out var version))
            {
                return RuntimeConfigCheck.Fail(UnreadableConfigKey);
            }

            described.Add((name, version));
        }

        var desktop = described.Where(entry => string.Equals(entry.Name, DotnetDesktopRuntime.FrameworkName, StringComparison.Ordinal)).ToList();

        if (desktop.Count != 1)
        {
            return RuntimeConfigCheck.Fail(WrongFrameworkKey);
        }

        var desktopVersion = desktop[0].Version;

        if (expectedVersion is not null)
        {
            if (!Version.TryParse(expectedVersion, out var expected))
            {
                throw new ArgumentException("a runtime version must be a real version, not '" + expectedVersion + "'", nameof(expectedVersion));
            }

            if (desktopVersion != expected)
            {
                return new RuntimeConfigCheck(false, WrongVersionKey, DotnetDesktopRuntime.FrameworkName, Format(desktopVersion), shapes, described.Count);
            }
        }
        else if (requiredMajor is not null && desktopVersion.Major != requiredMajor)
        {
            return new RuntimeConfigCheck(false, WrongVersionKey, DotnetDesktopRuntime.FrameworkName, Format(desktopVersion), shapes, described.Count);
        }

        if (installed is not null)
        {
            foreach (var entry in described)
            {
                if (!Satisfied(entry.Name, entry.Version, installed))
                {
                    return new RuntimeConfigCheck(false, UnavailableKey, entry.Name, Format(entry.Version), shapes, described.Count);
                }
            }
        }

        return new RuntimeConfigCheck(true, null, DotnetDesktopRuntime.FrameworkName, Format(desktopVersion), shapes, described.Count);
    }

    /// <summary>
    /// Whether an installed framework can satisfy a request for a version: the host rolls forward inside a
    /// major and minor, so any installed version of the same major and minor that is at least the request
    /// runs it. Nothing else does.
    /// </summary>
    private static bool Satisfied(string name, Version requested, IReadOnlyDictionary<string, IReadOnlyList<Version>> installed)
    {
        if (!installed.TryGetValue(name, out var versions) || versions is null)
        {
            return false;
        }

        return versions.Any(version =>
            version.Major == requested.Major && version.Minor == requested.Minor && version >= requested);
    }

    /// <summary>
    /// The framework entries a runtimeconfig declares, whatever shape it uses: the array form a WPF app
    /// publishes, the single entry form, or the included form of a self-contained publish.
    /// </summary>
    public static IReadOnlyList<JsonObject> FrameworkEntries(JsonObject runtimeOptions)
    {
        ArgumentNullException.ThrowIfNull(runtimeOptions);

        foreach (var key in new[] { "frameworks", "includedFrameworks", "framework" })
        {
            if (runtimeOptions[key] is JsonArray array)
            {
                return array.OfType<JsonObject>().ToList();
            }

            if (runtimeOptions[key] is JsonObject single)
            {
                return new[] { single };
            }
        }

        return Array.Empty<JsonObject>();
    }

    private static void RequireVersion(string version)
    {
        if (!Version.TryParse(version, out var parsed) || parsed.Major <= 0)
        {
            throw new ArgumentException("a runtime version must be a real version, not '" + version + "'", nameof(version));
        }
    }

    /// <summary>The version as the runtimeconfig writes it, or empty when there is none.</summary>
    public static string Format(Version? version) =>
        version is null ? string.Empty : version.ToString(3);
}

/// <summary>
/// What a runtimeconfig check found: whether the file can be written, and when it cannot, the catalog key
/// of the Arabic sentence that says why. The version and the number of descriptions are kept so a test can
/// assert the file names what it should.
/// </summary>
public sealed record RuntimeConfigCheck(bool IsValid, string? ErrorKey, string? FrameworkName, string? FrameworkVersion, int ShapeCount, int EntryCount)
{
    /// <summary>A file the host would refuse, with the key of the sentence that says why.</summary>
    public static RuntimeConfigCheck Fail(string errorKey) => new(false, errorKey, null, null, 0, 0);
}
