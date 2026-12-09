using System.Formats.Asn1;
using System.Security.Cryptography;
using Org.BouncyCastle.Math.EC.Rfc8032;

namespace SharedKernel.ServiceRecovery;

/// <summary>Verifies the RFC 8410 key used in a native Syncthing Ed25519 enrollment.</summary>
internal static class Ed25519RestoreKey
{
    /// <summary>The Ed25519 algorithm identifier from RFC 8410.</summary>
    internal const string Algorithm = "1.3.101.112";

    /// <summary>Derives the public key from the restored private seed and compares it with the certificate.</summary>
    internal static bool Matches(ReadOnlySpan<char> pem, ReadOnlySpan<byte> expectedPublicKey)
    {
        if (!PemEncoding.TryFind(pem, out var fields) || !pem[fields.Label].SequenceEqual("PRIVATE KEY"))
        {
            return false;
        }

        var der = new byte[fields.DecodedDataLength];
        try
        {
            if (!Convert.TryFromBase64Chars(pem[fields.Base64Data], der, out _))
            {
                return false;
            }

            var seed = ReadSeed(der);
            if (seed.Length != Ed25519.SecretKeySize)
            {
                return false;
            }

            Span<byte> derived = stackalloc byte[Ed25519.PublicKeySize];
            Ed25519.GeneratePublicKey(seed.Span, derived);
            return CryptographicOperations.FixedTimeEquals(derived, expectedPublicKey);
        }
        catch (AsnContentException)
        {
            return false;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(der);
        }
    }

    private static ReadOnlyMemory<byte> ReadSeed(byte[] der)
    {
        var root = new AsnReader(der, AsnEncodingRules.DER);
        var key = root.ReadSequence();
        root.ThrowIfNotEmpty();
        if (!key.TryReadInt32(out var version) || version is not (0 or 1))
        {
            return default;
        }

        var algorithm = key.ReadSequence();
        if (algorithm.ReadObjectIdentifier() != Algorithm || algorithm.HasData || !key.TryReadPrimitiveOctetString(out var wrapped))
        {
            return default;
        }

        // RFC 8410 wraps CurvePrivateKey inside the PKCS#8 privateKey OCTET STRING. Both views borrow the DER buffer.
        var inner = new AsnReader(wrapped, AsnEncodingRules.DER);
        if (!inner.TryReadPrimitiveOctetString(out var seed) || inner.HasData || !ValidOptionalFields(key, version))
        {
            return default;
        }

        return seed;
    }

    private static bool ValidOptionalFields(AsnReader key, int version)
    {
        var attributes = new Asn1Tag(TagClass.ContextSpecific, 0, isConstructed: true);
        if (key.HasData && key.PeekTag() == attributes)
        {
            _ = key.ReadSetOf(attributes);
        }

        if (!key.HasData)
        {
            return true;
        }

        var publicKey = new Asn1Tag(TagClass.ContextSpecific, 1);
        return version == 1 && key.TryReadPrimitiveBitString(out var unused, out var encoded, publicKey) && unused == 0 && encoded.Length == Ed25519.PublicKeySize && !key.HasData;
    }
}
