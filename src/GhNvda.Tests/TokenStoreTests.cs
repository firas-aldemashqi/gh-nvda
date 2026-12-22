using System.Security.Cryptography;
using System.Text;
using GhNvda.Contracts.Models;
using GhNvda.Services.Credentials;
using Xunit;

namespace GhNvda.Tests;

/// <summary>
/// The token store. The protector here is a stand-in, so these tests prove the store's own rules: the
/// file never holds the token in readable form, accounts cannot see each other, a damaged file costs
/// one account, and an account id can never escape the folder. DPAPI itself is Windows-only and is
/// covered by the guard test at the end.
/// </summary>
public class TokenStoreTests
{
    private const string Token = "gho_token_value_abcdefghijklmnop";

    [Fact]
    public async Task SaveThenLoad_ReturnsTheSameToken()
    {
        using var folder = new TempFolder();
        var store = new ProtectedFileTokenStore(folder.Path, new ReversingProtector());

        var original = new StoredToken("octocat", "octocat", Token, new[] { "repo", "user" }, DateTimeOffset.UtcNow.AddHours(8), "ghr_refresh", null);
        await store.SaveAsync(original);

        var loaded = await store.LoadAsync("octocat");

        Assert.NotNull(loaded);
        Assert.Equal(Token, loaded!.Token);
        Assert.Equal("octocat", loaded.Login);
        Assert.Equal(new[] { "repo", "user" }, loaded.Scopes);
        Assert.Equal("ghr_refresh", loaded.RefreshToken);
    }

    [Fact]
    public async Task TheFileOnDisk_NeverContainsTheTokenInReadableForm()
    {
        using var folder = new TempFolder();
        var store = new ProtectedFileTokenStore(folder.Path, new ReversingProtector());

        await store.SaveAsync(new StoredToken("octocat", "octocat", Token, Array.Empty<string>(), null));

        var file = store.PathFor("octocat");
        var text = Encoding.UTF8.GetString(await File.ReadAllBytesAsync(file));

        Assert.True(File.Exists(file));
        Assert.DoesNotContain(Token, text, StringComparison.Ordinal);
        Assert.DoesNotContain("octocat", text, StringComparison.Ordinal);
        Assert.EndsWith(".token", file, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TwoAccounts_LiveInTwoFilesAndCannotSeeEachOther()
    {
        using var folder = new TempFolder();
        var store = new ProtectedFileTokenStore(folder.Path, new ReversingProtector());

        await store.SaveAsync(new StoredToken("alice", "alice", "gho_alice_token_value_0001", Array.Empty<string>(), null));
        await store.SaveAsync(new StoredToken("bob", "bob", "gho_bob_token_value_0002", Array.Empty<string>(), null));

        Assert.Equal("gho_alice_token_value_0001", (await store.LoadAsync("alice"))!.Token);
        Assert.Equal("gho_bob_token_value_0002", (await store.LoadAsync("bob"))!.Token);
        Assert.Equal(2, Directory.GetFiles(folder.Path, "*.token").Length);
    }

    [Fact]
    public async Task Delete_RemovesTheTokenAndDeletingAMissingOneIsNotAnError()
    {
        using var folder = new TempFolder();
        var store = new ProtectedFileTokenStore(folder.Path, new ReversingProtector());

        await store.SaveAsync(new StoredToken("octocat", "octocat", Token, Array.Empty<string>(), null));
        await store.DeleteAsync("octocat");
        await store.DeleteAsync("octocat");

        Assert.Null(await store.LoadAsync("octocat"));
        Assert.False(File.Exists(store.PathFor("octocat")));
    }

    [Fact]
    public async Task ADamagedFile_ReadsAsNoTokenInsteadOfThrowing()
    {
        using var folder = new TempFolder();
        var store = new ProtectedFileTokenStore(folder.Path, new ReversingProtector());

        Directory.CreateDirectory(folder.Path);
        await File.WriteAllTextAsync(store.PathFor("octocat"), "this is not a protected blob");

        Assert.Null(await store.LoadAsync("octocat"));
    }

    [Fact]
    public async Task AnAccountIdThatLooksLikeAPath_StaysInsideTheFolder()
    {
        using var folder = new TempFolder();
        var store = new ProtectedFileTokenStore(folder.Path, new ReversingProtector());

        var path = store.PathFor("../../escape");

        Assert.Equal(folder.Path, Path.GetDirectoryName(path));
        Assert.DoesNotContain('/', Path.GetFileName(path));
        Assert.DoesNotContain("..", Path.GetFileName(path));

        await store.SaveAsync(new StoredToken("../../escape", "escape", Token, Array.Empty<string>(), null));
        Assert.Equal(Token, (await store.LoadAsync("../../escape"))!.Token);
    }

    [Fact]
    public void DpapiOutsideWindows_SaysSoInsteadOfWritingSomethingItCannotProtect()
    {
        if (OperatingSystem.IsWindows())
        {
            // The real thing needs a Windows profile; it is exercised on the build machine, not here.
            return;
        }

        var protector = new DpapiSecretProtector();

        Assert.Throws<PlatformNotSupportedException>(() => protector.Protect(new byte[] { 1, 2, 3 }));
        Assert.Throws<PlatformNotSupportedException>(() => protector.Unprotect(new byte[] { 1, 2, 3 }));
    }

    /// <summary>
    /// A protector with the same contract as DPAPI and none of its availability: it reverses the bytes
    /// and marks them, so a test can tell "encrypted" from "plain" without a Windows profile.
    /// </summary>
    private sealed class ReversingProtector : ISecretProtector
    {
        private static readonly byte[] Marker = "ENC1"u8.ToArray();

        public byte[] Protect(byte[] plaintext)
        {
            var reversed = plaintext.Reverse().ToArray();
            return Marker.Concat(reversed).ToArray();
        }

        public byte[] Unprotect(byte[] ciphertext)
        {
            if (ciphertext.Length < Marker.Length || !ciphertext.Take(Marker.Length).SequenceEqual(Marker))
            {
                throw new CryptographicException("Not a blob this protector wrote.");
            }

            return ciphertext.Skip(Marker.Length).Reverse().ToArray();
        }
    }
}
