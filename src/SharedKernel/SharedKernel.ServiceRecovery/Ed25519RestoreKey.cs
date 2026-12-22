using System.Formats.Asn1;
using System.Security.Cryptography;
using Org.BouncyCastle.Math.EC.Rfc8032;

namespace SharedKernel.ServiceRecovery;

/// <summary>Verifies the RFC 8410 key used in a native Syncthing Ed25519 enrollment.</summary>
internal static class Ed25519RestoreKey
{
    /// <summary>The Ed25519 algorithm identifier from RFC 8410.</summary>
    public const string Algorithm = "1.3.101.112";

    /// <summary>Derives the public key from the restored private seed and compares it with the certificate.</summary>
    public static bool Matches(ReadOnlySpan<char> pem, ReadOnlySpan<byte> expectedPublicKey)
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

        // WHY: RFC 8410 wraps CurvePrivateKey inside the PKCS#8 privateKey OCTET STRING. Both views borrow the DER buffer.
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
            ReadAttributes(key.ReadSetOf(attributes));
        }

        if (!key.HasData)
        {
            return true;
        }

        var publicKey = new Asn1Tag(TagClass.ContextSpecific, 1);
        return version == 1 && key.TryReadPrimitiveBitString(out var unused, out var encoded, publicKey) && unused == 0 && encoded.Length == Ed25519.PublicKeySize && !key.HasData;
    }

    private static void ReadAttributes(AsnReader attributes)
    {
        while (attributes.HasData)
        {
            var attribute = attributes.ReadSequence();
            _ = attribute.ReadObjectIdentifier();
            var values = attribute.ReadSetOf();
            attribute.ThrowIfNotEmpty();
            while (values.HasData)
            {
                CheckValueBounds(values.ReadEncodedValue());
            }
        }
    }

    private static void CheckValueBounds(ReadOnlyMemory<byte> encoded)
    {
        // WHY: attribute values are defined by their OID. Validate the boundaries of every nested element while leaving
        // their application-specific meanings alone. The heap stack permits deep, bounded input without recursion.
        var pending = new Stack<ReadOnlyMemory<byte>>();
        pending.Push(encoded);
        while (pending.TryPop(out var elements))
        {
            while (!elements.IsEmpty)
            {
                var tag = AsnDecoder.ReadEncodedValue(elements.Span, AsnEncodingRules.DER, out var offset, out var length, out var consumed);
                if (tag.IsConstructed)
                {
                    pending.Push(elements.Slice(offset, length));
                }

                elements = elements[consumed..];
            }
        }
    }
}
