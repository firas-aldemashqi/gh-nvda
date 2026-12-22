using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace GhNvda.Services.Credentials;

/// <summary>
/// Windows DPAPI, scoped to the current user: the ciphertext can only be read back by the same Windows
/// account on the same machine, so a copied file is useless to anyone else and the token never exists on
/// disk in a form that can be read.
/// https://learn.microsoft.com/en-us/windows/win32/api/dpapi/nf-dpapi-cryptprotectdata
///
/// Called through crypt32 directly rather than a NuGet package, because the rest of this app pulls no
/// package outside the test project and this is a two-function API. Both calls pass an optional entropy
/// blob (DPAPI takes a pointer to a DATA_BLOB there, not raw bytes) and CRYPTPROTECT_UI_FORBIDDEN, so a
/// locked profile produces a failure instead of a dialog nobody asked for.
/// </summary>
public sealed class DpapiSecretProtector : ISecretProtector
{
    /// <summary>Never show UI: a headless failure is better than a modal dialog nobody asked for.</summary>
    private const int CryptProtectUiForbidden = 0x1;

    /// <summary>
    /// Extra entropy, so a blob this app did not write cannot be decrypted even by the same user with
    /// the same DPAPI key. It is not a secret; it separates this app's blobs from any other's.
    /// </summary>
    private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("GhNvda.TokenStore.v1");

    /// <inheritdoc />
    public byte[] Protect(byte[] plaintext)
    {
        ArgumentNullException.ThrowIfNull(plaintext);

        if (!OperatingSystem.IsWindows())
        {
            throw new PlatformNotSupportedException("DPAPI is only available on Windows.");
        }

        return Transform(plaintext, protect: true);
    }

    /// <inheritdoc />
    public byte[] Unprotect(byte[] ciphertext)
    {
        ArgumentNullException.ThrowIfNull(ciphertext);

        if (!OperatingSystem.IsWindows())
        {
            throw new PlatformNotSupportedException("DPAPI is only available on Windows.");
        }

        return Transform(ciphertext, protect: false);
    }

    private static byte[] Transform(byte[] input, bool protect)
    {
        var inputBlob = new DataBlob
        {
            CbData = input.Length,
            PbData = Marshal.AllocHGlobal(input.Length),
        };
        var entropyBlob = new DataBlob
        {
            CbData = Entropy.Length,
            PbData = Marshal.AllocHGlobal(Entropy.Length),
        };

        try
        {
            Marshal.Copy(input, 0, inputBlob.PbData, input.Length);
            Marshal.Copy(Entropy, 0, entropyBlob.PbData, Entropy.Length);

            DataBlob outputBlob;
            var succeeded = protect
                ? CryptProtectData(ref inputBlob, null, ref entropyBlob, IntPtr.Zero, IntPtr.Zero, CryptProtectUiForbidden, out outputBlob)
                : CryptUnprotectData(ref inputBlob, IntPtr.Zero, ref entropyBlob, IntPtr.Zero, IntPtr.Zero, CryptProtectUiForbidden, out outputBlob);

            if (!succeeded)
            {
                throw new CryptographicException(
                    "DPAPI failed with error " +
                    Marshal.GetLastWin32Error().ToString(System.Globalization.CultureInfo.InvariantCulture) +
                    ".");
            }

            try
            {
                var result = new byte[outputBlob.CbData];
                Marshal.Copy(outputBlob.PbData, result, 0, outputBlob.CbData);
                return result;
            }
            finally
            {
                if (outputBlob.PbData != IntPtr.Zero)
                {
                    LocalFree(outputBlob.PbData);
                }
            }
        }
        finally
        {
            Marshal.FreeHGlobal(inputBlob.PbData);
            Marshal.FreeHGlobal(entropyBlob.PbData);
        }
    }

    [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CryptProtectData(
        ref DataBlob dataIn,
        string? dataDescription,
        ref DataBlob optionalEntropy,
        IntPtr reserved,
        IntPtr promptStruct,
        int flags,
        out DataBlob dataOut);

    [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CryptUnprotectData(
        ref DataBlob dataIn,
        IntPtr dataDescription,
        ref DataBlob optionalEntropy,
        IntPtr reserved,
        IntPtr promptStruct,
        int flags,
        out DataBlob dataOut);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr LocalFree(IntPtr memory);

    /// <summary>DPAPI's DATA_BLOB: a byte count and a pointer to the bytes.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct DataBlob
    {
        public int CbData;
        public IntPtr PbData;
    }
}
