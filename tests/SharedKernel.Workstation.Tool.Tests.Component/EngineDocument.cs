using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json.Nodes;

namespace SharedKernel.Workstation.Tool.Tests.Component;

/// <summary>Issues a disposable identity for one end of an engine connection.</summary>
internal static class EngineDocument
{
    /// <summary>Returns the document of standard input.</summary>
    /// <param name="isClient">Whether the identity is for the client <c>example-client</c>; otherwise it is for the server.</param>
    public static JsonObject Create(bool isClient)
    {
        var now = TimeProvider.System.GetUtcNow();
        using var rootKey = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        CertificateRequest rootRequest = new("CN=Example engine authority", rootKey, HashAlgorithmName.SHA256);
        rootRequest.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, true, 0, true));
        rootRequest.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.KeyCertSign, true));
        using var root = rootRequest.CreateSelfSigned(now.AddDays(-1), now.AddDays(7));

        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        CertificateRequest request = new("CN=example-client", key, HashAlgorithmName.SHA256);
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, true));
        request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature, true));
        request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension([new Oid(isClient ? "1.3.6.1.5.5.7.3.2" : "1.3.6.1.5.5.7.3.1")], true));
        SubjectAlternativeNameBuilder names = new();
        names.AddDnsName("example-client");
        names.AddIpAddress(IPAddress.Loopback);
        request.CertificateExtensions.Add(names.Build());
        using var certificate = request.Create(root, now.AddMinutes(-5), now.AddDays(1), RandomNumberGenerator.GetBytes(16));
        return new JsonObject
        {
            ["version"] = 1,
            ["role"] = isClient ? "client" : "server",
            ["ca"] = root.ExportCertificatePem(),
            ["certificate"] = certificate.ExportCertificatePem(),
            ["privateKey"] = key.ExportPkcs8PrivateKeyPem(),
        };
    }
}
