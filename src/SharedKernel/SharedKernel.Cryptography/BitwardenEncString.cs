using System.Security.Cryptography;
using System.Text;
using System.Text.Unicode;

namespace SharedKernel.Cryptography;

/// <summary>The type 2 encrypted string of the Bitwarden client scheme: <c>2.iv|ciphertext|mac</c>, AES-256-CBC with PKCS7 padding and HMAC-SHA256 over the IV and the ciphertext.</summary>
public static class BitwardenEncString
{
    private const string Prefix = "2.";
    private const int IvLength = 16;
    // The longest valid string: 3,145,664 cipher bytes (a plaintext of up to 3,145,663 bytes) in base64 plus the prefix, the iv, the MAC and the separators.
    private const int MaximumLength = 4_194_292;

    /// <summary>Encrypts with a fresh random IV.</summary>
    /// <param name="plaintext">The bytes to protect.</param>
    /// <param name="key">The key.</param>
    /// <returns>The type 2 string.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="key"/> is <see langword="null"/>.</exception>
    public static string Encrypt(ReadOnlySpan<byte> plaintext, BitwardenKey key)
        => Encrypt(plaintext, key, RandomNumberGenerator.GetBytes(IvLength));

    /// <summary>Encrypts with the given IV, which must be unique for each message under one key.</summary>
    /// <param name="plaintext">The bytes to protect.</param>
    /// <param name="key">The key.</param>
    /// <param name="iv">The 16-byte IV.</param>
    /// <returns>The type 2 string.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="key"/> is <see langword="null"/>.</exception>
    internal static string Encrypt(ReadOnlySpan<byte> plaintext, BitwardenKey key, byte[] iv)
    {
        ArgumentNullException.ThrowIfNull(key);
        using var aes = Aes.Create();
        aes.SetKey(key.Encryption);
        var cipher = aes.EncryptCbc(plaintext, iv, PaddingMode.PKCS7);
        var mac = HMACSHA256.HashData(key.Mac, Joined(iv, cipher));
        return $"{Prefix}{Convert.ToBase64String(iv)}|{Convert.ToBase64String(cipher)}|{Convert.ToBase64String(mac)}";
    }

    /// <summary>Encrypts UTF-8 text.</summary>
    /// <param name="text">The text.</param>
    /// <param name="key">The key.</param>
    /// <returns>The type 2 string.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> or <paramref name="key"/> is <see langword="null"/>.</exception>
    public static string EncryptText(string text, BitwardenKey key) => EncryptText(text, key, null);

    /// <summary>Encrypts UTF-8 text and hands the wiped plaintext buffer to <paramref name="afterWipe"/>, so that tests can prove that nothing is left behind.</summary>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> or <paramref name="key"/> is <see langword="null"/>.</exception>
    internal static string EncryptText(string text, BitwardenKey key, Action<byte[]>? afterWipe)
    {
        ArgumentNullException.ThrowIfNull(text);
        var bytes = Encoding.UTF8.GetBytes(text);
        try
        {
            return Encrypt(bytes, key);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(bytes);
            afterWipe?.Invoke(bytes);
        }
    }

    /// <summary>Verifies the MAC in constant time, and only then decrypts.</summary>
    /// <param name="value">The encrypted string.</param>
    /// <param name="key">The key.</param>
    /// <returns>The plaintext bytes; the caller clears them.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="value"/> or <paramref name="key"/> is <see langword="null"/>.</exception>
    /// <exception cref="CryptographicException">The value is malformed, was altered or was made with another key; the message never says which.</exception>
    public static byte[] Decrypt(string value, BitwardenKey key)
    {
        ArgumentNullException.ThrowIfNull(value);
        ArgumentNullException.ThrowIfNull(key);
        if (Parse(value) is not { } parsed || !CryptographicOperations.FixedTimeEquals(HMACSHA256.HashData(key.Mac, Joined(parsed.Iv, parsed.Cipher)), parsed.Mac))
        {
            throw Refused();
        }

        using var aes = Aes.Create();
        aes.SetKey(key.Encryption);
        try
        {
            return aes.DecryptCbc(parsed.Cipher, parsed.Iv, PaddingMode.PKCS7);
        }
        catch (CryptographicException)
        {
            throw Refused();
        }
    }

    /// <summary>Decrypts UTF-8 text.</summary>
    /// <param name="value">The encrypted string.</param>
    /// <param name="key">The key.</param>
    /// <returns>The text.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="value"/> or <paramref name="key"/> is <see langword="null"/>.</exception>
    /// <exception cref="CryptographicException">The value is malformed, was altered, was made with another key, or is not UTF-8.</exception>
    public static string DecryptText(string value, BitwardenKey key) => DecryptText(value, key, null);

    /// <summary>Decrypts UTF-8 text and hands the wiped plaintext buffer to <paramref name="afterWipe"/>, so that tests can prove that nothing is left behind.</summary>
    /// <exception cref="ArgumentNullException"><paramref name="value"/> or <paramref name="key"/> is <see langword="null"/>.</exception>
    /// <exception cref="CryptographicException">The value is malformed, was altered, was made with another key, or is not UTF-8.</exception>
    internal static string DecryptText(string value, BitwardenKey key, Action<byte[]>? afterWipe)
    {
        var bytes = Decrypt(value, key);
        try
        {
            return Utf8.IsValid(bytes) ? Encoding.UTF8.GetString(bytes) : throw Refused();
        }
        finally
        {
            CryptographicOperations.ZeroMemory(bytes);
            afterWipe?.Invoke(bytes);
        }
    }

    /// <summary>Creates the single refusal for every failure, so that a caller learns nothing about which part was wrong.</summary>
    internal static CryptographicException Refused() => new("The encrypted value could not be verified.");

    private static byte[] Joined(byte[] iv, byte[] cipher)
    {
        var all = new byte[iv.Length + cipher.Length];
        iv.CopyTo(all, 0);
        cipher.CopyTo(all, iv.Length);
        return all;
    }

    // The parts are base64 and the string is bounded. The iv length is checked here because the cipher rejects another length with an exception of a different type. Every other length is covered by the checks that follow: a MAC of the wrong length never compares equal, and the cipher refuses an empty or incomplete block with a CryptographicException.
    private static (byte[] Iv, byte[] Cipher, byte[] Mac)? Parse(string value)
    {
        if (value.Length is 0 or > MaximumLength || !value.StartsWith(Prefix, StringComparison.Ordinal))
        {
            return null;
        }

        var parts = value[Prefix.Length..].Split('|');
        if (parts.Length != 3 || Decode(parts[0]) is not { Length: IvLength } iv || Decode(parts[1]) is not { } cipher || Decode(parts[2]) is not { } mac)
        {
            return null;
        }

        return (iv, cipher, mac);
    }

    private static byte[]? Decode(string text)
    {
        var buffer = new byte[text.Length];
        return Convert.TryFromBase64String(text, buffer, out var written) ? buffer[..written] : null;
    }
}
