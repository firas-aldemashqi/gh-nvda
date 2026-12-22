using System.IO;
using System.Reflection;
using GhNvda.Services.Installation;

namespace GhNvda.Installer;

/// <summary>
/// The payload this installer carries inside itself. One file to download, no folder beside it, nothing to
/// unpack by hand: the installer extracts what it carries into a temporary folder of its own, installs
/// from there, and deletes it again.
///
/// A payload folder next to the executable still wins when there is one, so a developer can run the
/// installer against a fresh build without repacking the resource.
/// </summary>
public static class EmbeddedPayload
{
    /// <summary>The folder beside the executable a developer can use instead of the embedded copy.</summary>
    public const string BesideTheExe = "payload";

    /// <summary>
    /// Opens the payload. The result must be disposed: disposing removes the temporary folder, and it is
    /// called from a finally so a failed or cancelled install cleans up as well.
    /// </summary>
    public static PayloadLease Open()
    {
        var beside = Path.Combine(AppContext.BaseDirectory, BesideTheExe);

        if (Directory.Exists(beside) && Directory.EnumerateFiles(beside, "*", SearchOption.AllDirectories).Any())
        {
            return new PayloadLease(beside, temporary: null);
        }

        var stream = typeof(EmbeddedPayload).Assembly.GetManifestResourceStream(PayloadExtractor.ResourceName)
            ?? throw new InvalidOperationException(PayloadExtractor.MissingPayloadKey);

        var directory = PayloadExtractor.CreateTemporaryDirectory();

        try
        {
            using (stream)
            {
                PayloadExtractor.Extract(stream, directory);
            }
        }
        catch
        {
            PayloadExtractor.DeleteTemporaryDirectory(directory);
            throw;
        }

        return new PayloadLease(directory, directory);
    }

    /// <summary>The extracted payload, and the temporary folder to remove when the install ends.</summary>
    public sealed class PayloadLease : IDisposable
    {
        private bool _disposed;

        internal PayloadLease(string directory, string? temporary)
        {
            Directory = directory;
            Temporary = temporary;
        }

        /// <summary>The folder the payload was laid down in.</summary>
        public string Directory { get; }

        /// <summary>The folder to remove afterwards, or null when the payload came from beside the exe.</summary>
        public string? Temporary { get; }

        /// <inheritdoc />
        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            PayloadExtractor.DeleteTemporaryDirectory(Temporary);
        }
    }
}
