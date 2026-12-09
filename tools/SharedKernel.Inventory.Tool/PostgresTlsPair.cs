using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace SharedKernel.Inventory.Tool;

/// <summary>Decides whether a private key and a certificate are one identity: the certificate's public key is the public key of the private key.</summary>
internal static class PostgresTlsPair
{
    /// <summary>Compares the public key that the private key derives with the one in the certificate.</summary>
    /// <param name="encoded">The PEM of an unencrypted private key; the caller zeroes it.</param>
    /// <param name="certificate">The certificate.</param>
    /// <returns><see langword="true"/> when they match, <see langword="false"/> when they differ, or <see langword="null"/> when the key is not an unencrypted EC or RSA private key.</returns>
    internal static bool? Matches(ReadOnlySpan<byte> encoded, X509Certificate2 certificate)
    {
        var pem = new char[encoded.Length];
        try
        {
            System.Text.Encoding.ASCII.GetChars(encoded, pem);
            return Compare(pem, certificate);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(System.Runtime.InteropServices.MemoryMarshal.AsBytes(pem.AsSpan()));
        }
    }

    private static bool? Compare(char[] pem, X509Certificate2 certificate)
    {
        try
        {
            using var ec = ECDsa.Create();
            ec.ImportFromPem(pem);
            using var published = certificate.GetECDsaPublicKey();
            return published is not null && ec.ExportSubjectPublicKeyInfo().AsSpan().SequenceEqual(published.ExportSubjectPublicKeyInfo());
        }
        catch (Exception ex) when (ex is CryptographicException or ArgumentException)
        {
            // Not an EC key; the next family decides.
        }

        try
        {
            using var rsa = RSA.Create();
            rsa.ImportFromPem(pem);
            using var published = certificate.GetRSAPublicKey();
            return published is not null && rsa.ExportSubjectPublicKeyInfo().AsSpan().SequenceEqual(published.ExportSubjectPublicKeyInfo());
        }
        catch (Exception ex) when (ex is CryptographicException or ArgumentException)
        {
            return null;
        }
    }
}
