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
    /// the SDK wrote: the target framework, the config properties, anything a later SDK adds. Only the
    /// framework entry changes, and its version comes from the runtime being described.
    ///
    /// <paramref name="carry"/> true means the runtime sits in the app's folder, so the framework is
    /// declared as included; false means it is borrowed from the machine, so it stays a framework
    /// reference. Returns null when the text is not a runtimeconfig this can rewrite.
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

            var entry = new JsonObject
            {
                ["name"] = DotnetDesktopRuntime.FrameworkName,
                ["version"] = frameworkVersion,
            };

            if (carry)
            {
                options.Remove("framework");
                options["includedFrameworks"] = new JsonArray(entry);
            }
            else
            {
                options.Remove("includedFrameworks");
                options["framework"] = entry;
            }

            return root.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
        }
        catch (JsonException)
        {
            return null;
        }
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
