using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using GhNvda.Contracts.Abstractions;
using GhNvda.Contracts.Localization;
using GhNvda.Contracts.Logging;
using GhNvda.Contracts.Models;

namespace GhNvda.Services.Credentials;

/// <summary>
/// The token store: one file per account under the user's own AppData, every byte of it encrypted by
/// <see cref="ISecretProtector"/>. The plaintext token exists only in memory, between the decrypt and
/// the next request.
///
/// Why a file per account and not one settings file: signing out of one account must not be able to
/// damage another, and a corrupt file costs one account instead of all of them. Writes go to a
/// temporary file and are moved into place, so a crash mid-write leaves the previous token intact
/// rather than half a token.
/// </summary>
public sealed class ProtectedFileTokenStore : ITokenStore
{
    private const string Extension = ".token";
    private const string TemporaryExtension = ".tmp";

    private static readonly JsonSerializerOptions Json = new()
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    private readonly string _directory;
    private readonly ISecretProtector _protector;
    private readonly IAppLogger? _logger;
    private readonly SemaphoreSlim _gate = new(1, 1);

    /// <summary>Creates the store in one folder, encrypting with one protector.</summary>
    public ProtectedFileTokenStore(string directory, ISecretProtector protector, IAppLogger? logger = null)
    {
        _directory = directory;
        _protector = protector;
        _logger = logger;
    }

    /// <summary>The folder the encrypted tokens live in, so the app can show the user where they are.</summary>
    public string Directory => _directory;

    /// <summary>
    /// Lists saved account ids by scanning token files in the credentials directory, newest first.
    /// Used as a recovery path when settings.json lost LastAccountLogin while an encrypted token still exists.
    /// </summary>
    public async Task<IReadOnlyList<string>> ListAccountIdsAsync()
    {
        await _gate.WaitAsync().ConfigureAwait(false);

        try
        {
            if (!System.IO.Directory.Exists(_directory))
            {
                return Array.Empty<string>();
            }

            return System.IO.Directory
                .EnumerateFiles(_directory, "*" + Extension)
                .Select(path => new FileInfo(path))
                .OrderByDescending(info => info.LastWriteTimeUtc)
                .Select(info => Path.GetFileNameWithoutExtension(info.Name))
                .Where(name => !string.IsNullOrWhiteSpace(name))
                .ToList();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return Array.Empty<string>();
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <inheritdoc />
    public async Task<StoredToken?> LoadAsync(string accountId)
    {
        var path = PathFor(accountId);

        await _gate.WaitAsync().ConfigureAwait(false);

        try
        {
            if (!File.Exists(path))
            {
                return null;
            }

            var cipher = await File.ReadAllBytesAsync(path).ConfigureAwait(false);
            var record = Read(cipher);

            if (record?.Token is not { Length: > 0 } || record.Login is not { Length: > 0 })
            {
                return null;
            }

            return new StoredToken(
                string.IsNullOrEmpty(record.AccountId) ? accountId : record.AccountId!,
                record.Login!,
                record.Token!,
                record.Scopes ?? Array.Empty<string>(),
                record.ExpiresAt,
                record.RefreshToken,
                record.RefreshTokenExpiresAt);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // An unreadable token is the same as no token: the user signs in again. Nothing about the
            // failure is logged here, because the store never writes a token anywhere and a log line
            // about one is the last place it should appear.
            return null;
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <inheritdoc />
    public async Task SaveAsync(StoredToken token)
    {
        ArgumentNullException.ThrowIfNull(token);

        var path = PathFor(token.AccountId);
        var record = new TokenRecord
        {
            AccountId = token.AccountId,
            Login = token.Login,
            Token = token.Token,
            Scopes = token.Scopes.ToArray(),
            ExpiresAt = token.ExpiresAt,
            RefreshToken = token.RefreshToken,
            RefreshTokenExpiresAt = token.RefreshTokenExpiresAt,
        };

        var plaintext = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(record, Json));
        var cipher = _protector.Protect(plaintext);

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

    /// <inheritdoc />
    public async Task DeleteAsync(string accountId)
    {
        var path = PathFor(accountId);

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
            // A token that cannot be deleted is still a token nobody can read: report nothing here and
            // let the caller's sign-out stand.
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>
    /// Where one account's token lives. The account id becomes a file name, so anything that is not
    /// a letter, a digit, a dash or an underscore is replaced. A dot goes too: GitHub logins never
    /// contain one, and refusing it means no run of dots can ever look like a path fragment.
    /// </summary>
    public string PathFor(string accountId)
    {
        if (string.IsNullOrWhiteSpace(accountId))
        {
            throw new ArgumentException("An account id is required.", nameof(accountId));
        }

        var builder = new StringBuilder(accountId.Length);

        foreach (var character in accountId)
        {
            builder.Append(char.IsLetterOrDigit(character) || character is '-' or '_' ? character : '_');
        }

        return Path.Combine(_directory, builder.ToString().ToLowerInvariant() + Extension);
    }

    private TokenRecord? Read(byte[] cipher)
    {
        byte[] plaintext;

        try
        {
            plaintext = _protector.Unprotect(cipher);
        }
        catch (Exception exception) when (exception is CryptographicException or PlatformNotSupportedException or DllNotFoundException)
        {
            // Log only that decryption failed, never any secret or ciphertext bytes.
            _logger?.Warning(LogOperations.AuthRestore, LogMessages.TokenUnreadable);
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize<TokenRecord>(plaintext, Json);
        }
        catch (JsonException)
        {
            _logger?.Warning(LogOperations.AuthRestore, LogMessages.TokenUnreadable);
            return null;
        }
    }

    /// <summary>The on-disk shape, encrypted as a whole. Never log an instance of it.</summary>
    private sealed class TokenRecord
    {
        [JsonPropertyName("account")]
        public string? AccountId { get; set; }

        [JsonPropertyName("login")]
        public string? Login { get; set; }

        [JsonPropertyName("token")]
        public string? Token { get; set; }

        [JsonPropertyName("scopes")]
        public string[]? Scopes { get; set; }

        [JsonPropertyName("expiresAt")]
        public DateTimeOffset? ExpiresAt { get; set; }

        [JsonPropertyName("refreshToken")]
        public string? RefreshToken { get; set; }

        [JsonPropertyName("refreshTokenExpiresAt")]
        public DateTimeOffset? RefreshTokenExpiresAt { get; set; }
    }
}
