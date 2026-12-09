using System.Formats.Asn1;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Xml.Linq;
using Org.BouncyCastle.Asn1;
using Org.BouncyCastle.Asn1.Pkcs;
using Org.BouncyCastle.Asn1.X509;
using Org.BouncyCastle.Crypto.Parameters;
using Org.BouncyCastle.Pkcs;
using Org.BouncyCastle.X509;
using SharedKernel.Encodings;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Enrols an ephemeral identity and writes its native files inside the private test directory.</summary>
internal static class SyncthingRestoreFixture
{
    /// <summary>Writes a native EC identity and returns the formatted ID expected by its paired peers.</summary>
    internal static string Write(string directory)
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var request = new CertificateRequest("CN=syncthing", key, HashAlgorithmName.SHA256);
        using var certificate = request.CreateSelfSigned(DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch.AddYears(2));
        File.WriteAllText(Path.Join(directory, "key.pem"), key.ExportECPrivateKeyPem());
        File.WriteAllText(Path.Join(directory, "cert.pem"), certificate.ExportCertificatePem());
        return DeviceId(certificate);
    }

    /// <summary>Writes an ephemeral RSA TLS pair for installations carrying an older identity.</summary>
    internal static string WriteRsa(string directory)
    {
        using var key = RSA.Create(2048);
        var request = new CertificateRequest("CN=syncthing", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        using var certificate = request.CreateSelfSigned(DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch.AddYears(2));
        File.WriteAllText(Path.Join(directory, "key.pem"), key.ExportRSAPrivateKeyPem());
        File.WriteAllText(Path.Join(directory, "cert.pem"), certificate.ExportCertificatePem());
        return DeviceId(certificate);
    }

    /// <summary>Writes an RFC 8410 subject key in an independently signed synthetic certificate.</summary>
    internal static string WriteEd25519(string directory)
    {
        var key = new Ed25519PrivateKeyParameters(RandomNumberGenerator.GetBytes(32));
        var publicInfo = SubjectPublicKeyInfoFactory.CreateSubjectPublicKeyInfo(key.GeneratePublicKey()).GetEncoded();
        var subject = new X500DistinguishedName("CN=syncthing");
        var request = new CertificateRequest(subject, PublicKey.CreateFromSubjectPublicKeyInfo(publicInfo, out _), HashAlgorithmName.SHA256);
        using var issuer = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        using var certificate = request.Create(subject, X509SignatureGenerator.CreateForECDsa(issuer), DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch.AddYears(2), [1]);
        var encoded = PrivateKeyInfoFactory.CreatePrivateKeyInfo(key).GetEncoded();
        File.WriteAllText(Path.Join(directory, "key.pem"), PemEncoding.WriteString("PRIVATE KEY", encoded));
        File.WriteAllText(Path.Join(directory, "cert.pem"), certificate.ExportCertificatePem());
        CryptographicOperations.ZeroMemory(encoded);
        return DeviceId(certificate);
    }

    /// <summary>Reencodes a generated short PKCS#8 envelope using an indefinite BER length.</summary>
    internal static void WriteIndefiniteKey(string directory)
    {
        var path = Path.Join(directory, "key.pem");
        var pem = File.ReadAllText(path);
        var fields = PemEncoding.Find(pem);
        var original = Convert.FromBase64String(pem[fields.Base64Data]);
        byte[] encoded = [0x30, 0x80, .. original.AsSpan(2), 0x00, 0x00];
        File.WriteAllText(path, PemEncoding.WriteString("PRIVATE KEY", encoded));
        CryptographicOperations.ZeroMemory(original);
        CryptographicOperations.ZeroMemory(encoded);
    }

    /// <summary>Adds optional attributes with a truncated OID or truncated nested attribute value.</summary>
    internal static void WriteBrokenAttributes(string directory, bool nestedValue)
    {
        var path = Path.Join(directory, "key.pem");
        var pem = File.ReadAllText(path);
        var der = Convert.FromBase64String(pem[PemEncoding.Find(pem).Base64Data]);
        var info = PrivateKeyInfo.GetInstance(der);
        var canonical = new PrivateKeyInfo(info.PrivateKeyAlgorithm, info.ParsePrivateKey()).GetEncoded();
        // Both outer lengths are complete. Only the innermost child claims more bytes than are present.
        byte[] attributes = nestedValue ? [0xa0, 0x0c, 0x30, 0x0a, 0x06, 0x01, 0x2a, 0x31, 0x05, 0x30, 0x03, 0x04, 0x03, 0x00] : [0xa0, 0x05, 0x30, 0x03, 0x06, 0x03, 0x01];
        byte[] encoded = [0x30, (byte)(canonical[1] + attributes.Length), .. canonical.AsSpan(2), .. attributes];
        File.WriteAllText(path, PemEncoding.WriteString("PRIVATE KEY", encoded));
        CryptographicOperations.ZeroMemory(der);
        CryptographicOperations.ZeroMemory(encoded);
        CryptographicOperations.ZeroMemory(canonical);
    }

    /// <summary>Writes an RFC 5958 envelope around the generated seed with independent optional public and attribute fields.</summary>
    internal static void WriteOptionalKey(string directory, int version, bool attributes, bool publicKey, bool replaceSeed)
    {
        var path = Path.Join(directory, "key.pem");
        var pem = File.ReadAllText(path);
        var der = Convert.FromBase64String(pem[PemEncoding.Find(pem).Base64Data]);
        var wrapped = PrivateKeyInfo.GetInstance(der).ParsePrivateKey().GetEncoded();
        if (replaceSeed)
        {
            wrapped[^1] ^= 1;
        }

        var writer = new AsnWriter(AsnEncodingRules.DER);
        using (writer.PushSequence())
        {
            writer.WriteInteger(version);
            using (writer.PushSequence())
            {
                writer.WriteObjectIdentifier("1.3.101.112");
            }

            writer.WriteOctetString(wrapped);
            if (attributes)
            {
                using (writer.PushSetOf(new Asn1Tag(TagClass.ContextSpecific, 0)))
                {
                    using (writer.PushSequence())
                    {
                        writer.WriteObjectIdentifier("1.2.840.113549.1.9.20");
                        using (writer.PushSetOf())
                        {
                            writer.WriteCharacterString(UniversalTagNumber.BMPString, "fixture");
                        }
                    }

                    using (writer.PushSequence())
                    {
                        writer.WriteObjectIdentifier("1.3.6.1.4.1.32473.1");
                        using (writer.PushSetOf())
                        using (writer.PushSequence())
                        {
                            writer.WriteCharacterString(UniversalTagNumber.UTF8String, "fixture");
                        }
                    }
                }
            }

            if (publicKey)
            {
                using var cert = X509Certificate2.CreateFromPem(File.ReadAllText(Path.Join(directory, "cert.pem")));
                writer.WriteBitString(cert.GetPublicKey(), tag: new Asn1Tag(TagClass.ContextSpecific, 1));
            }
        }

        var encoded = writer.Encode();
        File.WriteAllText(path, PemEncoding.WriteString("PRIVATE KEY", encoded));
        CryptographicOperations.ZeroMemory(der);
        CryptographicOperations.ZeroMemory(wrapped);
        CryptographicOperations.ZeroMemory(encoded);
    }

    /// <summary>Writes a syntactically valid PKCS#8 envelope containing a truncated Ed25519 seed.</summary>
    internal static void WriteShortSeed(string path)
    {
        var algorithm = new AlgorithmIdentifier(new DerObjectIdentifier("1.3.101.112"));
        var info = new PrivateKeyInfo(algorithm, new DerOctetString(new byte[15]));
        File.WriteAllText(path, PemEncoding.WriteString("PRIVATE KEY", info.GetEncoded()));
    }

    private static string DeviceId(X509Certificate2 certificate)
    {
        var hash = Base32.Encode(SHA256.HashData(certificate.RawData));
        var blocks = hash.Chunk(13).Select(chars => new string(chars) + CheckDigit(chars));
        return string.Join('-', string.Concat(blocks).Chunk(7).Select(chars => new string(chars)));
    }

    private static char CheckDigit(char[] characters)
    {
        var sum = characters.Select((character, position) =>
        {
            var value = Base32.Alphabet.IndexOf(character, StringComparison.Ordinal) << (position % 2);
            return value % 32 + value / 32;
        }).Sum();
        return Base32.Alphabet[(-sum) & 31];
    }

    /// <summary>Writes native registration and three folder witnesses.</summary>
    internal static void WriteConfig(string path, string device) =>
        new XElement("configuration", new XElement("device", new XAttribute("id", device)),
            new XElement("folder", new XAttribute("id", "photos")), new XElement("folder", new XAttribute("label", "Archive")),
            new XElement("folder", new XAttribute("path", "/sync/mail"))).Save(Path.Join(path, "config.xml"));

    /// <summary>Invokes the operator command tree.</summary>
    internal static async Task<(int ExitCode, string Output, string Error)> Invoke(string directory, string device, params string[] folders) =>
        await InventoryCommandHarness.Invoke(["syncthing", "verify-restore", "--config-dir", directory, "--expect-device-id", device,
            .. folders.SelectMany(folder => new[] { "--expect-folder", folder })]);

    /// <summary>Requires a refusal with a redacted diagnostic.</summary>
    internal static async Task Refused(string directory, string device, params string[] folders)
    {
        var result = await Invoke(directory, device, folders);
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldBeEmpty();
        result.Error.Trim().ShouldBe("The restored Syncthing files do not establish the declared device and folders.");
    }
}
