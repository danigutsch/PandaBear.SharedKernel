using System.Formats.Asn1;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace SharedKernel.Workstation;

/// <summary>Checks that a certificate is exactly the one that an end of the engine connection may use. A message never quotes a certificate.</summary>
internal static class EngineCertificate
{
    private const string ServerUsage = "1.3.6.1.5.5.7.3.1";
    private const string ClientUsage = "1.3.6.1.5.5.7.3.2";
    private const string CommonName = "2.5.4.3";
    private const string EcPublicKey = "1.2.840.10045.2.1";

    /// <summary>P-256, P-384, and P-521.</summary>
    private static readonly string[] Curves = ["1.2.840.10045.3.1.7", "1.3.132.0.34", "1.3.132.0.35"];

    /// <summary>RSA PKCS #1 and ECDSA, each with SHA-256, SHA-384, and SHA-512.</summary>
    private static readonly string[] Signatures =
    [
        "1.2.840.113549.1.1.11", "1.2.840.113549.1.1.12", "1.2.840.113549.1.1.13", "1.2.840.10045.4.3.2", "1.2.840.10045.4.3.3", "1.2.840.10045.4.3.4",
    ];

    /// <summary>
    /// Checks a certificate, its private key, and the authority that must have issued it directly, and returns the digests of both
    /// certificates.
    /// </summary>
    /// <param name="ca">The authority as PEM.</param>
    /// <param name="certificate">The certificate as PEM.</param>
    /// <param name="privateKey">The private key as PEM.</param>
    /// <param name="role">The end that uses the certificate.</param>
    /// <param name="clientName">The name of the client.</param>
    /// <exception cref="InvalidOperationException">A certificate is unreadable, expired, or meant for another purpose, or the key does not fit.</exception>
    public static string Verify(string ca, string certificate, string privateKey, EngineRole role, string clientName)
    {
        try
        {
            using var root = X509Certificate2.CreateFromPem(ca);
            using var leaf = X509Certificate2.CreateFromPem(certificate, privateKey);
            var usage = role == EngineRole.Server ? ServerUsage : ClientUsage;
            Require(IsAuthority(root), "The authority must be self-issued, may only sign certificates, and must allow no further authority (path length 0).");
            Require(IsStrong(root) && IsStrong(leaf), "The keys of the authority and the certificate must be RSA keys of at least 2048 bits or EC keys on P-256, P-384, or P-521.");
            Require(IsSignedStrongly(root) && IsSignedStrongly(leaf), "The authority and the certificate must be signed with RSA PKCS #1 or ECDSA, and SHA-256, SHA-384, or SHA-512.");
            Require(IsLeaf(leaf, usage), "The certificate must be for a digital signature and only for its end of the connection, and must fit the private key.");
            Require(leaf.MatchesHostname(role == EngineRole.Server ? "127.0.0.1" : clientName, allowWildcards: false, allowCommonName: false),
                "The certificate must have the alternative name 127.0.0.1 for the server, or the declared name for the client.");
            Require(role == EngineRole.Server || HasOneName(leaf, clientName), "The client certificate must have the declared name as its only common name.");
            Require(IsIssued(root, leaf, usage), "The certificate must be valid now and issued directly by the authority.");
            return $"{root.GetCertHashString(HashAlgorithmName.SHA256)}\n{leaf.GetCertHashString(HashAlgorithmName.SHA256)}\n";
        }
        catch (Exception exception) when (exception is CryptographicException or AsnContentException or ArgumentException)
        {
            // WHY: The messages of the PEM reader can describe the key, so only the kind of the problem is told.
            throw new InvalidOperationException("A certificate or the private key cannot be read, or the key does not belong to the certificate.");
        }
    }

    private static void Require(bool isMet, string problem)
    {
        if (!isMet)
        {
            throw new InvalidOperationException(problem);
        }
    }

    private static bool IsAuthority(X509Certificate2 root) =>
        Extension<X509BasicConstraintsExtension>(root) is { CertificateAuthority: true, HasPathLengthConstraint: true, PathLengthConstraint: 0 }
        && root.SubjectName.RawData.AsSpan().SequenceEqual(root.IssuerName.RawData)
        && Extension<X509KeyUsageExtension>(root)?.KeyUsages == X509KeyUsageFlags.KeyCertSign;

    private static bool IsStrong(X509Certificate2 certificate)
    {
        using var rsa = certificate.GetRSAPublicKey();
        return rsa is not null ? rsa.KeySize >= 2048 : certificate.PublicKey.Oid.Value == EcPublicKey && Curves.Contains(Curve(certificate), StringComparer.Ordinal);
    }

    /// <summary>Returns the object identifier of the curve, or <see langword="null"/> when the certificate describes the curve itself.</summary>
    private static string? Curve(X509Certificate2 certificate)
    {
        var parameters = certificate.PublicKey.EncodedParameters?.RawData ?? [];
        return AsnDecoder.TryReadEncodedValue(parameters, AsnEncodingRules.DER, out var tag, out _, out _, out _) && tag == Asn1Tag.ObjectIdentifier
            ? AsnDecoder.ReadObjectIdentifier(parameters, AsnEncodingRules.DER, out _)
            : null;
    }

    private static bool IsSignedStrongly(X509Certificate2 certificate) => Signatures.Contains(certificate.SignatureAlgorithm.Value, StringComparer.Ordinal);

    private static bool IsLeaf(X509Certificate2 leaf, string usage) =>
        leaf.HasPrivateKey
        && Extension<X509BasicConstraintsExtension>(leaf)?.CertificateAuthority == false
        && Extension<X509KeyUsageExtension>(leaf)?.KeyUsages == X509KeyUsageFlags.DigitalSignature
        && Extension<X509EnhancedKeyUsageExtension>(leaf)?.EnhancedKeyUsages is { Count: 1 } usages
        && usages[0].Value == usage;

    /// <summary>Reports whether the subject has exactly one common name. The server compares it, and several names could be read differently.</summary>
    private static bool HasOneName(X509Certificate2 leaf, string clientName)
    {
        var subject = leaf.SubjectName.EnumerateRelativeDistinguishedNames().ToArray();
        return !subject.Any(static name => name.HasMultipleElements)
            && subject.Where(static name => name.GetSingleElementType().Value == CommonName).Select(static name => name.GetSingleElementValue())
                .SequenceEqual([clientName], StringComparer.Ordinal);
    }

    private static bool IsIssued(X509Certificate2 root, X509Certificate2 leaf, string usage)
    {
        using X509Chain chain = new();
        chain.ChainPolicy.TrustMode = X509ChainTrustMode.CustomRootTrust;
        chain.ChainPolicy.CustomTrustStore.Add(root);

        // WHY: A private authority of one connection publishes no revocation list; a new authority replaces the old one.
        chain.ChainPolicy.RevocationMode = X509RevocationMode.NoCheck;
        chain.ChainPolicy.DisableCertificateDownloads = true;
        chain.ChainPolicy.ApplicationPolicy.Add(new Oid(usage));
        return chain.Build(leaf)
            && chain.ChainElements.Count == 2
            && chain.ChainElements[1].Certificate.RawData.AsSpan().SequenceEqual(root.RawData);
    }

    private static T? Extension<T>(X509Certificate2 certificate)
        where T : X509Extension
    {
        T[] extensions = [.. certificate.Extensions.OfType<T>()];
        return extensions is [var extension] ? extension : null;
    }
}
