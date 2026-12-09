using System.Security.Cryptography;
using Org.BouncyCastle.Asn1;
using Org.BouncyCastle.Asn1.Pkcs;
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

            var info = PrivateKeyInfo.GetInstance(der);
            if (info.PrivateKeyAlgorithm.Algorithm.Id != Algorithm || info.PrivateKeyAlgorithm.Parameters is not null)
            {
                return false;
            }

            var seed = Asn1OctetString.GetInstance(info.ParsePrivateKey()).GetOctets();
            try
            {
                if (seed.Length != Ed25519.SecretKeySize)
                {
                    return false;
                }

                Span<byte> derived = stackalloc byte[Ed25519.PublicKeySize];
                Ed25519.GeneratePublicKey(seed, derived);
                return CryptographicOperations.FixedTimeEquals(derived, expectedPublicKey);
            }
            finally
            {
                CryptographicOperations.ZeroMemory(seed);
            }
        }
        finally
        {
            CryptographicOperations.ZeroMemory(der);
        }
    }
}
