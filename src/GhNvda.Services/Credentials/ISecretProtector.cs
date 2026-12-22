namespace GhNvda.Services.Credentials;

/// <summary>
/// Encrypts bytes so they can sit on disk. The real implementation is Windows DPAPI scoped to the
/// current user; the interface exists so the store's file format, its isolation between accounts and
/// its behaviour on a damaged file can be tested on a machine without DPAPI.
/// </summary>
public interface ISecretProtector
{
    /// <summary>Encrypts plaintext. The result is what gets written.</summary>
    byte[] Protect(byte[] plaintext);

    /// <summary>Decrypts what <see cref="Protect"/> produced. Throws when the bytes are not ours.</summary>
    byte[] Unprotect(byte[] ciphertext);
}
