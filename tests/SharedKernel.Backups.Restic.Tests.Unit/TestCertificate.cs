using System.Formats.Asn1;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using SharedKernel.Encodings;

namespace SharedKernel.Backups.Restic.Tests.Unit;

/// <summary>A throwaway certificate and the Syncthing device ID that derives from it.</summary>
/// <param name="Pem">The certificate.</param>
/// <param name="Device">The device ID.</param>
/// <param name="Key">The private key.</param>
internal sealed record TestCertificate(string Pem, string Device, string Key)
{
    /// <summary>Creates a certificate with a new key.</summary>
    public static TestCertificate Create()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        CertificateRequest request = new("CN=device", key, HashAlgorithmName.SHA256);
        return Create(request, key.ExportECPrivateKeyPem());
    }

    /// <summary>Creates a certificate with a new RSA key.</summary>
    public static TestCertificate CreateRsa()
    {
        using var key = RSA.Create(3072);
        CertificateRequest request = new("CN=device", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        return Create(request, key.ExportRSAPrivateKeyPem());
    }

    /// <summary>Creates a certificate that names the Ed25519 algorithm, with arbitrary keys.</summary>
    public static TestCertificate CreateEd25519()
    {
        const string Algorithm = "1.3.101.112";
        using var signer = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        PublicKey key = new(new Oid(Algorithm), null, new AsnEncodedData(new Oid(Algorithm), new byte[32]));
        CertificateRequest request = new(new X500DistinguishedName("CN=device"), key, HashAlgorithmName.SHA256);
        using var certificate = request.Create(
            request.SubjectName, X509SignatureGenerator.CreateForECDsa(signer), DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch.AddYears(100), [1]);
        return Of(certificate, signer.ExportPkcs8PrivateKeyPem());
    }

    /// <summary>Returns a private key that holds the public point of <paramref name="key"/> and the secret value of another key.</summary>
    public static string WithOtherSecret(string key)
    {
        using var own = ECDsa.Create();
        own.ImportFromPem(key);
        using var other = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        AsnWriter writer = new(AsnEncodingRules.DER);
        var point = own.ExportParameters(includePrivateParameters: false).Q;
        using (writer.PushSequence())
        {
            writer.WriteInteger(1);
            writer.WriteOctetString(other.ExportParameters(includePrivateParameters: true).D);
            using (writer.PushSequence(new Asn1Tag(TagClass.ContextSpecific, 0)))
            {
                writer.WriteObjectIdentifier("1.2.840.10045.3.1.7");
            }

            using (writer.PushSequence(new Asn1Tag(TagClass.ContextSpecific, 1)))
            {
                writer.WriteBitString([4, .. point.X!, .. point.Y!]);
            }
        }

        return PemEncoding.WriteString("EC PRIVATE KEY", writer.Encode());
    }

    private static TestCertificate Create(CertificateRequest request, string key)
    {
        using var certificate = request.CreateSelfSigned(DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch.AddYears(100));
        return Of(certificate, key);
    }

    private static TestCertificate Of(X509Certificate2 certificate, string key) =>
        new(certificate.ExportCertificatePem(), DeviceOf(certificate.GetCertHash(HashAlgorithmName.SHA256)), key);

    private static string DeviceOf(byte[] fingerprint)
    {
        var digest = Base32.Encode(fingerprint);
        var text = string.Concat(Enumerable.Range(0, 4).Select(index => digest.Substring(index * 13, 13)).Select(static block => block + CheckDigit(block)));
        return string.Join('-', text.Chunk(7).Select(static group => new string(group)));
    }

    private static char CheckDigit(string block)
    {
        var sum = block.Select(static (character, index) => Base32.Alphabet.IndexOf(character, StringComparison.Ordinal) * (1 + (index % 2)))
            .Sum(static addend => (addend / 32) + (addend % 32));
        return Base32.Alphabet[(32 - (sum % 32)) % 32];
    }
}
