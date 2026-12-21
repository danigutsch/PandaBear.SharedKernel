using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace SharedKernel.Cryptography;

/// <summary>The password-derived keys of the Bitwarden client scheme.</summary>
public static class BitwardenKeys
{
    /// <summary>Derives the 32-byte master key. The salt is the trimmed, lower-case email for PBKDF2 and its SHA-256 for Argon2id.</summary>
    /// <param name="password">The master password as UTF-8 bytes.</param>
    /// <param name="email">The account address.</param>
    /// <param name="kdf">The settings, already validated.</param>
    /// <returns>The master key; the caller clears it.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="email"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The Argon2id settings exceed the limits of the primitive.</exception>
    public static byte[] MasterKey(ReadOnlySpan<byte> password, string email, BitwardenKdf kdf)
    {
        ArgumentNullException.ThrowIfNull(email);

        // WHY: The salt is the account address, which is not secret, so it is not wiped.
        var salt = Encoding.UTF8.GetBytes(CultureInfo.InvariantCulture.TextInfo.ToLower(email.Trim()));
        if (!kdf.Argon2id)
        {
            return Rfc2898DeriveBytes.Pbkdf2(password, salt, kdf.Iterations, HashAlgorithmName.SHA256, 32);
        }

        return Argon2id.Derive(password, SHA256.HashData(salt), new Argon2idParameters(kdf.Iterations, checked(kdf.MemoryMebibytes * 1024), kdf.Parallelism, 32, Argon2idLimits.Bitwarden));
    }

    /// <summary>Derives what the server stores to authenticate the account: one PBKDF2 round over the master key with the password as salt, in base64.</summary>
    /// <param name="masterKey">The master key.</param>
    /// <param name="password">The master password as UTF-8 bytes.</param>
    /// <returns>The base64 hash.</returns>
    public static string MasterPasswordHash(ReadOnlySpan<byte> masterKey, ReadOnlySpan<byte> password) => MasterPasswordHash(masterKey, password, null);

    /// <summary>Derives the master password hash and hands the wiped working buffer to <paramref name="afterWipe"/>, so that tests can prove that nothing is left behind.</summary>
    internal static string MasterPasswordHash(ReadOnlySpan<byte> masterKey, ReadOnlySpan<byte> password, Action<byte[]>? afterWipe)
    {
        var hash = Rfc2898DeriveBytes.Pbkdf2(masterKey, password, 1, HashAlgorithmName.SHA256, 32);
        try
        {
            return Convert.ToBase64String(hash);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(hash);
            afterWipe?.Invoke(hash);
        }
    }

    /// <summary>Expands the master key into the encryption and MAC keys with HKDF-Expand-SHA256 and the labels <c>enc</c> and <c>mac</c>.</summary>
    /// <param name="masterKey">The 32-byte master key.</param>
    /// <returns>The stretched key; the caller disposes it.</returns>
    public static BitwardenKey Stretch(ReadOnlySpan<byte> masterKey) => Stretch(masterKey, null);

    /// <summary>Expands the master key and hands the wiped working buffer to <paramref name="afterWipe"/>, so that tests can prove that nothing is left behind.</summary>
    internal static BitwardenKey Stretch(ReadOnlySpan<byte> masterKey, Action<byte[]>? afterWipe)
    {
        var both = new byte[BitwardenKey.Length];
        try
        {
            HKDF.Expand(HashAlgorithmName.SHA256, masterKey, both.AsSpan(0, 32), "enc"u8);
            HKDF.Expand(HashAlgorithmName.SHA256, masterKey, both.AsSpan(32), "mac"u8);
            return new BitwardenKey(both);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(both);
            afterWipe?.Invoke(both);
        }
    }
}
