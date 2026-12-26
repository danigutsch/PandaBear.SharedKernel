using System.Formats.Asn1;
using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json.Nodes;

namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>Issues disposable certificates for both ends of an engine connection. A property that a test sets makes one of them wrong.</summary>
/// <param name="Role">The end that uses the certificate.</param>
internal sealed record EngineCertificates(EngineRole Role)
{
    /// <summary>The declared name of the client.</summary>
    public const string ClientName = "example-client";

    /// <summary>The object identifier of the curve P-256.</summary>
    public const string P256 = "1.2.840.10045.3.1.7";

    /// <summary>Gets the declaration that the certificates are for.</summary>
    public static EngineDeclaration Declaration { get; } = new("example", 24_443, ClientName, "Example", 1234);

    /// <summary>Gets the path length of the authority.</summary>
    public int PathLength { get; init; }

    /// <summary>Gets the usage of the key of the authority.</summary>
    public X509KeyUsageFlags AuthorityUsage { get; init; } = X509KeyUsageFlags.KeyCertSign;

    /// <summary>Gets the usage of the key of the certificate.</summary>
    public X509KeyUsageFlags Usage { get; init; } = X509KeyUsageFlags.DigitalSignature;

    /// <summary>Gets the end that the certificate is for.</summary>
    public EngineRole Purpose { get; init; } = Role;

    /// <summary>Gets whether the certificate is also for the other end.</summary>
    public bool IsForBothEnds { get; init; }

    /// <summary>Gets whether the certificate may itself issue certificates.</summary>
    public bool IsAuthority { get; init; }

    /// <summary>Gets the common names of the certificate.</summary>
    public string[] CommonNames { get; init; } = [Role == EngineRole.Client ? ClientName : "Example engine"];

    /// <summary>Gets whether the common name shares its part of the subject with another attribute.</summary>
    public bool HasCombinedName { get; init; }

    /// <summary>Gets the alternative DNS name of a client, or the alternative address of a server.</summary>
    public string AlternativeName { get; init; } = Role == EngineRole.Client ? ClientName : "127.0.0.1";

    /// <summary>Gets how long the certificate is still valid.</summary>
    public TimeSpan Remaining { get; init; } = TimeSpan.FromDays(1);

    /// <summary>Gets the bits of the RSA keys of the authority and the certificate, or <see langword="null"/> for P-256 keys.</summary>
    public (int Authority, int Leaf)? RsaKeySizes { get; init; }

    /// <summary>Gets the object identifiers of the curves of the authority and the certificate, which count without RSA keys.</summary>
    public (string Authority, string Leaf) Curves { get; init; } = (P256, P256);

    /// <summary>Gets the encoded curves that replace those of the authority and the certificate, or <see langword="null"/> for the real ones.</summary>
    public (byte[]? Authority, byte[]? Leaf) EncodedCurves { get; init; }

    /// <summary>Gets whether the authority is signed with SHA-1 instead of SHA-256.</summary>
    public bool HasSha1Authority { get; init; }

    /// <summary>Gets whether the certificate is signed with SHA-1 instead of SHA-256.</summary>
    public bool HasSha1Leaf { get; init; }

    /// <summary>Returns client certificates that are wrong in one way.</summary>
    public static EngineCertificates Wrong(string kind)
    {
        EngineCertificates valid = new(EngineRole.Client);
        return kind switch
        {
            "authority-with-path" => valid with { PathLength = 1 },
            "authority-with-other-usage" => valid with { AuthorityUsage = X509KeyUsageFlags.KeyCertSign | X509KeyUsageFlags.CrlSign },
            "weak-authority-key" => valid with { RsaKeySizes = (1024, 2048) },
            "weak-leaf-key" => valid with { RsaKeySizes = (2048, 1024) },
            "sha1-authority" => valid with { HasSha1Authority = true },
            "sha1-leaf" => valid with { HasSha1Leaf = true },
            "leaf-with-other-usage" => valid with { Usage = X509KeyUsageFlags.DigitalSignature | X509KeyUsageFlags.KeyEncipherment },
            "leaf-for-other-end" => valid with { Purpose = EngineRole.Server },
            "leaf-for-both-ends" => valid with { IsForBothEnds = true },
            "leaf-is-authority" => valid with { IsAuthority = true },
            "other-alternative-name" => valid with { AlternativeName = "other-client" },
            "other-common-name" => valid with { CommonNames = ["other-client"] },
            "two-common-names" => valid with { CommonNames = [ClientName, "other-client"] },
            "combined-name" => valid with { HasCombinedName = true },
            "expired" => valid with { Remaining = TimeSpan.FromDays(-1) },
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "There is no such certificate."),
        };
    }

    /// <summary>Issues a valid identity for the declaration.</summary>
    public static EngineIdentity Identity(EngineRole role)
    {
        var (ca, certificate, privateKey) = new EngineCertificates(role).Issue();
        return EngineIdentity.Create(ca, certificate, privateKey, role, ClientName);
    }

    /// <summary>Returns the protected document with PEM texts.</summary>
    public static byte[] Document(string role, (string Ca, string Certificate, string PrivateKey) pem) => Encoding.UTF8.GetBytes(new JsonObject
    {
        ["version"] = 1,
        ["role"] = role,
        ["ca"] = pem.Ca,
        ["certificate"] = pem.Certificate,
        ["privateKey"] = pem.PrivateKey,
    }.ToJsonString());

    /// <summary>Issues a certificate with a new authority.</summary>
    public (string Ca, string Certificate, string PrivateKey) Issue()
    {
        var now = TimeProvider.System.GetUtcNow();
        using var rootKey = Key(RsaKeySizes?.Authority, Curves.Authority);
        var rootRequest = Request(new X500DistinguishedName("CN=Example engine authority"), rootKey, EncodedCurves.Authority);
        rootRequest.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, true, PathLength, true));
        rootRequest.CertificateExtensions.Add(new X509KeyUsageExtension(AuthorityUsage, true));
        using var root = rootRequest.Create(
            rootRequest.SubjectName, Generator(rootKey, HasSha1Authority), now.AddDays(-10), now.AddDays(7), RandomNumberGenerator.GetBytes(16));

        using var key = Key(RsaKeySizes?.Leaf, Curves.Leaf);
        var request = Request(Subject(), key, EncodedCurves.Leaf);
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(IsAuthority, false, 0, true));
        request.CertificateExtensions.Add(new X509KeyUsageExtension(Usage, true));
        request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension(Purposes(), true));
        SubjectAlternativeNameBuilder names = new();
        if (IPAddress.TryParse(AlternativeName, out var address))
        {
            names.AddIpAddress(address);
        }
        else
        {
            names.AddDnsName(AlternativeName);
        }

        request.CertificateExtensions.Add(names.Build());
        using var certificate = request.Create(
            root.SubjectName, Generator(rootKey, HasSha1Leaf), now.AddDays(-5), now + Remaining, RandomNumberGenerator.GetBytes(16));
        return (root.ExportCertificatePem(), certificate.ExportCertificatePem(), key.ExportPkcs8PrivateKeyPem());
    }

    private static AsymmetricAlgorithm Key(int? rsaKeySize, string curve) => rsaKeySize is { } size ? RSA.Create(size) : ECDsa.Create(ECCurve.CreateFromValue(curve));

    private static CertificateRequest Request(X500DistinguishedName subject, AsymmetricAlgorithm key, byte[]? encodedCurve)
    {
        if (key is RSA rsa)
        {
            return new CertificateRequest(subject, rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        }

        CertificateRequest request = new(subject, (ECDsa)key, HashAlgorithmName.SHA256);
        return encodedCurve is null
            ? request
            : new CertificateRequest(
                subject, new PublicKey(request.PublicKey.Oid, new AsnEncodedData(encodedCurve), request.PublicKey.EncodedKeyValue), HashAlgorithmName.SHA256);
    }

    private static X509SignatureGenerator Generator(AsymmetricAlgorithm key, bool hasSha1) => key switch
    {
        RSA rsa => X509SignatureGenerator.CreateForRSA(rsa, RSASignaturePadding.Pkcs1),
        _ when hasSha1 => new Sha1SignatureGenerator((ECDsa)key),
        _ => X509SignatureGenerator.CreateForECDsa((ECDsa)key),
    };

    private static void Attribute(AsnWriter writer, string type, string value)
    {
        using (writer.PushSequence())
        {
            writer.WriteObjectIdentifier(type);
            writer.WriteCharacterString(UniversalTagNumber.UTF8String, value);
        }
    }

    private OidCollection Purposes()
    {
        const string server = "1.3.6.1.5.5.7.3.1";
        const string client = "1.3.6.1.5.5.7.3.2";
        return IsForBothEnds ? [new Oid(server), new Oid(client)] : [new Oid(Purpose == EngineRole.Server ? server : client)];
    }

    private X500DistinguishedName Subject()
    {
        AsnWriter writer = new(AsnEncodingRules.DER);
        using (writer.PushSequence())
        {
            foreach (var name in CommonNames)
            {
                using (writer.PushSetOf())
                {
                    Attribute(writer, "2.5.4.3", name);
                    if (HasCombinedName)
                    {
                        Attribute(writer, "2.5.4.11", "Example");
                    }
                }
            }
        }

        return new X500DistinguishedName(writer.Encode());
    }
}
