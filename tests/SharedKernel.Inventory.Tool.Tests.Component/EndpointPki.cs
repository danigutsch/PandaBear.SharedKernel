using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Creates throwaway certificate authorities and server certificates in memory, so no key material is ever stored.</summary>
internal sealed class EndpointPki : IDisposable
{
    private readonly X509Certificate2 authority;
    private readonly List<X509Certificate2> issued = [];

    /// <summary>Creates an authority that is valid for ten years either side of <paramref name="now"/>.</summary>
    /// <param name="subject">The authority's common name.</param>
    /// <param name="now">The moment that validity is measured from.</param>
    internal EndpointPki(string subject, DateTimeOffset now)
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var request = new CertificateRequest($"CN={subject}", key, HashAlgorithmName.SHA256);
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, false, 0, true));
        request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.KeyCertSign | X509KeyUsageFlags.CrlSign, true));
        authority = request.CreateSelfSigned(now.AddDays(-3650), now.AddDays(3650));
    }

    /// <summary>Gets the authority certificate as PEM, which is public and is what a declaration's trust bundle holds.</summary>
    internal string AuthorityPem => authority.ExportCertificatePem();

    /// <summary>Issues a server certificate with the given subject alternative names.</summary>
    /// <param name="validFrom">When the certificate becomes valid.</param>
    /// <param name="validTo">When the certificate expires.</param>
    /// <param name="names">The DNS names, or IP addresses, that it covers.</param>
    internal X509Certificate2 Issue(DateTimeOffset validFrom, DateTimeOffset validTo, params string[] names)
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var request = new CertificateRequest($"CN={names[0]}", key, HashAlgorithmName.SHA256);
        var alternative = new SubjectAlternativeNameBuilder();
        foreach (var name in names)
        {
            if (IPAddress.TryParse(name, out var ip))
            {
                alternative.AddIpAddress(ip);
            }
            else
            {
                alternative.AddDnsName(name);
            }
        }

        request.CertificateExtensions.Add(alternative.Build());
        request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension([new Oid("1.3.6.1.5.5.7.3.1")], false));
        var serial = RandomNumberGenerator.GetBytes(8);
        serial[0] &= 0x7F;
        using var signed = request.Create(authority, validFrom, validTo, serial);
        var certificate = Servable(signed.CopyWithPrivateKey(key));
        issued.Add(certificate);
        return certificate;
    }

    /// <summary>Issues a server certificate that has a subject and no subject alternative name.</summary>
    /// <param name="validFrom">When the certificate becomes valid.</param>
    /// <param name="validTo">When the certificate expires.</param>
    /// <param name="subject">The common name.</param>
    internal X509Certificate2 IssueWithoutNames(DateTimeOffset validFrom, DateTimeOffset validTo, string subject)
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var request = new CertificateRequest($"CN={subject}", key, HashAlgorithmName.SHA256);
        using var signed = request.Create(authority, validFrom, validTo, RandomNumberGenerator.GetBytes(8).Select(static (b, i) => i == 0 ? (byte)(b & 0x7F) : b).ToArray());
        var certificate = Servable(signed.CopyWithPrivateKey(key));
        issued.Add(certificate);
        return certificate;
    }

    /// <summary>Makes a certificate with an in-memory key usable by a TLS server on Windows, whose TLS provider needs a key that a store holds.</summary>
    private static X509Certificate2 Servable(X509Certificate2 certificate)
    {
        if (!OperatingSystem.IsWindows())
        {
            return certificate;
        }

        using (certificate)
        {
            return X509CertificateLoader.LoadPkcs12(certificate.Export(X509ContentType.Pkcs12), null);
        }
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        foreach (var certificate in issued)
        {
            certificate.Dispose();
        }

        authority.Dispose();
    }
}
