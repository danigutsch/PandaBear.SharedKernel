using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Creates throwaway self-signed identities of other algorithms in memory, to prove that the checks do not depend on what the tool itself mints.</summary>
internal static class PostgresTlsKeys
{
    /// <summary>Creates an RSA identity, signed with the given hash.</summary>
    /// <param name="now">The moment the certificate becomes valid.</param>
    /// <param name="hash">The signature hash.</param>
    /// <param name="withNames">Whether the certificate carries a subject alternative name for <c>192.0.2.34</c>.</param>
    /// <param name="padding">The signature padding.</param>
    internal static (string Certificate, string Key) Rsa(DateTimeOffset now, HashAlgorithmName hash, bool withNames = true, RSASignaturePadding? padding = null)
    {
        using var key = RSA.Create(2048);
        return Issue(new CertificateRequest("CN=pg-primary", key, hash, padding ?? RSASignaturePadding.Pkcs1), key.ExportPkcs8PrivateKeyPem(), now, withNames);
    }

    /// <summary>Creates an EC identity on the given curve, signed with the given hash.</summary>
    /// <param name="now">The moment the certificate becomes valid.</param>
    /// <param name="curve">The curve.</param>
    /// <param name="hash">The signature hash.</param>
    /// <param name="withNames">Whether the certificate carries a subject alternative name for <c>192.0.2.34</c>.</param>
    internal static (string Certificate, string Key) Ec(DateTimeOffset now, ECCurve curve, HashAlgorithmName hash, bool withNames = true)
    {
        using var key = ECDsa.Create(curve);
        return Issue(new CertificateRequest("CN=pg-primary", key, hash), key.ExportPkcs8PrivateKeyPem(), now, withNames);
    }

    private static (string Certificate, string Key) Issue(CertificateRequest request, string key, DateTimeOffset now, bool withNames)
    {
        if (withNames)
        {
            var names = new SubjectAlternativeNameBuilder();
            names.AddIpAddress(System.Net.IPAddress.Parse("192.0.2.34"));
            names.AddDnsName("db.example.test");
            request.CertificateExtensions.Add(names.Build());
        }

        using var certificate = request.CreateSelfSigned(now.AddDays(-1), now.AddDays(30));
        return (certificate.ExportCertificatePem(), key);
    }
}
