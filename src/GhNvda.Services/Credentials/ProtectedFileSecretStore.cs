using System.Security.Cryptography;
using System.Text;

namespace GhNvda.Services.Credentials;

/// <summary>
/// A store for the assistant's provider keys: one file per key, in the same credentials folder the
/// GitHub token uses, and encrypted by the same <see cref="ISecretProtector"/> — DPAPI at current-user
/// scope, so the ciphertext can only be read back by this Windows account on this machine.
///
/// It is a separate class from the token store because the shapes differ: a token is a record with a
/// login, scopes and an expiry, a provider key is one opaque string. What they share is the rules, and
/// those are here too: the plaintext exists only in memory, a write goes to a temporary file and is
/// moved into place, and nothing in this class logs anything.
/// </summary>
public sealed class ProtectedFileSecretStore
{
    private const string Extension = ".key";
    private const string TemporaryExtension = ".tmp";

    private readonly string _directory;
    private readonly ISecretProtector _protector;
    private readonly SemaphoreSlim _gate = new(1, 1);

    /// <summary>Creates the store in one folder, encrypting with one protector.</summary>
    public ProtectedFileSecretStore(string directory, ISecretProtector protector)
    {
        _directory = directory;
        _protector = protector;
    }

    /// <summary>The folder the encrypted secrets live in.</summary>
    public string Directory => _directory;

    /// <summary>True when a secret is stored under this name.</summary>
    public Task<bool> ExistsAsync(string name) => Task.FromResult(Exists(name));

    /// <summary>
    /// The same answer without a task, for a screen that has to paint a key's state while it builds.
    /// It is a file existence check, so it does not touch the protector.
    /// </summary>
    public bool Exists(string name) => File.Exists(PathFor(name));

    /// <summary>Reads one secret, or null when there is none or it cannot be decrypted.</summary>
    public async Task<string?> LoadAsync(string name)
    {
        var path = PathFor(name);

        await _gate.WaitAsync().ConfigureAwait(false);

        try
        {
            if (!File.Exists(path))
            {
                return null;
            }

            var cipher = await File.ReadAllBytesAsync(path).ConfigureAwait(false);
            var plaintext = _protector.Unprotect(cipher);
            var secret = Encoding.UTF8.GetString(plaintext);

            return string.IsNullOrWhiteSpace(secret) ? null : secret;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or CryptographicException or PlatformNotSupportedException or DllNotFoundException)
        {
            // An unreadable secret is the same as no secret: the user enters the key again. Nothing
            // about the failure is logged here, because the store never writes a key anywhere.
            return null;
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Saves or replaces one secret.</summary>
    public async Task SaveAsync(string name, string secret)
    {
        if (string.IsNullOrWhiteSpace(secret))
        {
            throw new ArgumentException("A secret is required.", nameof(secret));
        }

        var path = PathFor(name);
        var cipher = _protector.Protect(Encoding.UTF8.GetBytes(secret));

        await _gate.WaitAsync().ConfigureAwait(false);

        try
        {
            System.IO.Directory.CreateDirectory(_directory);

            var temporary = path + TemporaryExtension;
            await File.WriteAllBytesAsync(temporary, cipher).ConfigureAwait(false);
            File.Move(temporary, path, overwrite: true);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Removes one secret. Removing a missing secret is not an error.</summary>
    public async Task DeleteAsync(string name)
    {
        var path = PathFor(name);

        await _gate.WaitAsync().ConfigureAwait(false);

        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // A secret that cannot be deleted is still unreadable; the caller's removal stands.
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>
    /// Where one secret lives. The name becomes a file name, so anything that is not a letter, a digit,
    /// a dash or an underscore is replaced — the same rule the token store uses, for the same reason.
    /// </summary>
    public string PathFor(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new ArgumentException("A secret name is required.", nameof(name));
        }

        var builder = new StringBuilder(name.Length);

        foreach (var character in name)
        {
            builder.Append(char.IsLetterOrDigit(character) || character is '-' or '_' ? character : '_');
        }

        return Path.Combine(_directory, builder.ToString().ToLowerInvariant() + Extension);
    }
}
