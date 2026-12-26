using System.Formats.Asn1;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>Signs a disposable certificate with ECDSA and SHA-1, which <see cref="CertificateRequest"/> itself refuses to do.</summary>
/// <param name="key">The key of the issuer.</param>
internal sealed class Sha1SignatureGenerator(ECDsa key) : X509SignatureGenerator
{
    /// <inheritdoc />
    public override byte[] GetSignatureAlgorithmIdentifier(HashAlgorithmName hashAlgorithm)
    {
        AsnWriter writer = new(AsnEncodingRules.DER);
        using (writer.PushSequence())
        {
            writer.WriteObjectIdentifier("1.2.840.10045.4.1");
        }

        return writer.Encode();
    }

    /// <inheritdoc />
    public override byte[] SignData(byte[] data, HashAlgorithmName hashAlgorithm) =>
        key.SignData(data, HashAlgorithmName.SHA1, DSASignatureFormat.Rfc3279DerSequence);

    /// <inheritdoc />
    protected override PublicKey BuildPublicKey() => new(key);
}
