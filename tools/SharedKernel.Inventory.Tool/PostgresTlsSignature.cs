using System.Formats.Asn1;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace SharedKernel.Inventory.Tool;

/// <summary>Checks that a certificate's signature verifies under its own public key. A chain build trusts a root by presence and never checks the root's own signature, so a self-signed identity needs this check to prove that it is intact.</summary>
internal static class PostgresTlsSignature
{
    /// <summary>Verifies the signature of the DER certificate against the certificate's public key.</summary>
    /// <param name="certificate">The certificate.</param>
    /// <returns><see langword="true"/> when the signature verifies, <see langword="false"/> when it does not, or <see langword="null"/> when the algorithm is not one that this check knows.</returns>
    internal static bool? Verifies(X509Certificate2 certificate)
    {
        try
        {
            var outer = new AsnReader(certificate.RawData, AsnEncodingRules.DER).ReadSequence();
            var signed = outer.ReadEncodedValue();
            var algorithm = outer.ReadSequence().ReadObjectIdentifier();
            var signature = outer.ReadBitString(out _);
            var (hash, ecdsa) = algorithm switch
            {
                "1.2.840.10045.4.3.2" => (HashAlgorithmName.SHA256, true),
                "1.2.840.10045.4.3.3" => (HashAlgorithmName.SHA384, true),
                "1.2.840.10045.4.3.4" => (HashAlgorithmName.SHA512, true),
                "1.2.840.113549.1.1.11" => (HashAlgorithmName.SHA256, false),
                "1.2.840.113549.1.1.12" => (HashAlgorithmName.SHA384, false),
                "1.2.840.113549.1.1.13" => (HashAlgorithmName.SHA512, false),
                _ => (default, false)
            };
            return hash.Name is null ? null : ecdsa ? Ecdsa(certificate, signed.Span, signature, hash) : Rsa(certificate, signed.Span, signature, hash);
        }
        catch (Exception ex) when (ex is AsnContentException or CryptographicException)
        {
            return false;
        }
    }

    private static bool? Ecdsa(X509Certificate2 certificate, ReadOnlySpan<byte> signed, byte[] signature, HashAlgorithmName hash)
    {
        using var key = certificate.GetECDsaPublicKey();
        return key?.VerifyData(signed, signature, hash, DSASignatureFormat.Rfc3279DerSequence);
    }

    private static bool? Rsa(X509Certificate2 certificate, ReadOnlySpan<byte> signed, byte[] signature, HashAlgorithmName hash)
    {
        using var key = certificate.GetRSAPublicKey();
        return key?.VerifyData(signed, signature, hash, RSASignaturePadding.Pkcs1);
    }
}
