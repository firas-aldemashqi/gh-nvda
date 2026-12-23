using System.Reflection;

namespace GhNvda.Services.Assistant;

/// <summary>
/// Which Copilot runtime this build installs. The version is not written in the code: it is the one the
/// SDK package pinned, stamped into this assembly at build time from the package's own
/// <c>CopilotCliVersion</c>, so upgrading the package moves the installer with it and the two can never
/// disagree about which bundle the SDK will load.
/// </summary>
public static class CopilotRuntimeInfo
{
    /// <summary>The metadata key the build stamps.</summary>
    private const string VersionKey = "CopilotCliVersion";

    /// <summary>
    /// The release for this build, or null when the version was not stamped in. Null is not a failure the
    /// user sees: the provider then reports that Copilot is not available in this build.
    /// </summary>
    public static CopilotRuntimeRelease? Release()
    {
        var version = StampedVersion();

        if (string.IsNullOrWhiteSpace(version))
        {
            return null;
        }

        return new CopilotRuntimeRelease(version, CopilotRuntimeInstaller.WindowsPlatform, "github-copilot-" + version + "-" + CopilotRuntimeInstaller.WindowsPlatform + ".tgz");
    }

    /// <summary>The version the package pinned, read from this assembly's metadata.</summary>
    public static string? StampedVersion() =>
        typeof(CopilotRuntimeInfo).Assembly
            .GetCustomAttributes<AssemblyMetadataAttribute>()
            .FirstOrDefault(attribute => string.Equals(attribute.Key, VersionKey, StringComparison.Ordinal))
            ?.Value;
}
