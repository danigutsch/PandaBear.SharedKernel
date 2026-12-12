using System.Security.Cryptography;

namespace SharedKernel.Cryptography;

/// <summary>The RSA-2048 key pair of an account or organization and the type 4 string (RSA-OAEP with SHA-1) that wraps a key to a public key.</summary>
public static class BitwardenRsa
{
    private const string Prefix = "4.";

    /// <summary>Generates a 2048-bit key pair.</summary>
    /// <param name="publicKey">The SubjectPublicKeyInfo DER of the public key.</param>
    /// <param name="privateKey">The PKCS#8 DER of the private key; the caller clears it.</param>
    public static void Generate(out byte[] publicKey, out byte[] privateKey)
    {
        using var rsa = RSA.Create(2048);
        publicKey = rsa.ExportSubjectPublicKeyInfo();
        privateKey = rsa.ExportPkcs8PrivateKey();
    }

    /// <summary>Derives the SubjectPublicKeyInfo DER of the public half of a private key.</summary>
    /// <param name="privateKey">The PKCS#8 DER of the private key.</param>
    /// <returns>The SubjectPublicKeyInfo DER.</returns>
    /// <exception cref="CryptographicException">The private key is not usable.</exception>
    public static byte[] PublicKeyOf(ReadOnlySpan<byte> privateKey)
    {
        using var rsa = RSA.Create();
        rsa.ImportPkcs8PrivateKey(privateKey, out _);
        return rsa.ExportSubjectPublicKeyInfo();
    }

    /// <summary>Wraps a payload to a public key.</summary>
    /// <param name="payload">The key bytes.</param>
    /// <param name="publicKey">The SubjectPublicKeyInfo DER.</param>
    /// <returns>The type 4 string.</returns>
    /// <exception cref="CryptographicException">The public key is not a usable RSA-2048 key.</exception>
    public static string Wrap(ReadOnlySpan<byte> payload, ReadOnlySpan<byte> publicKey)
    {
        using var rsa = RSA.Create();
        rsa.ImportSubjectPublicKeyInfo(publicKey, out _);
        if (rsa.KeySize != 2048)
        {
            throw new CryptographicException("The public key is not an RSA-2048 key.");
        }

        return Prefix + Convert.ToBase64String(rsa.Encrypt(payload, RSAEncryptionPadding.OaepSHA1));
    }

    /// <summary>Unwraps a type 4 string.</summary>
    /// <param name="value">The wrapped value.</param>
    /// <param name="privateKey">The PKCS#8 DER of the private key.</param>
    /// <returns>The payload; the caller clears it.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="value"/> is <see langword="null"/>.</exception>
    /// <exception cref="CryptographicException">The value is malformed or was wrapped to another key; the message never says which.</exception>
    public static byte[] Unwrap(string value, ReadOnlySpan<byte> privateKey)
    {
        ArgumentNullException.ThrowIfNull(value);
        try
        {
            if (!value.StartsWith(Prefix, StringComparison.Ordinal))
            {
                throw BitwardenEncString.Refused();
            }

            using var rsa = RSA.Create();
            rsa.ImportPkcs8PrivateKey(privateKey, out _);
            return rsa.Decrypt(Convert.FromBase64String(value[Prefix.Length..]), RSAEncryptionPadding.OaepSHA1);
        }
        catch (Exception ex) when (ex is FormatException or CryptographicException)
        {
            throw BitwardenEncString.Refused();
        }
    }
}
