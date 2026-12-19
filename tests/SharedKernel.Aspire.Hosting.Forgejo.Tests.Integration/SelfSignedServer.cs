using System.Net.Security;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace SharedKernel.Aspire.Hosting.Forgejo.Tests.Integration;

/// <summary>Issues a certificate for localhost and hands out clients that trust this certificate and nothing else.</summary>
internal sealed class SelfSignedServer : IDisposable
{
    private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("forgejo-https-");

    /// <summary>Issues the certificate and writes its public half where Git can read it.</summary>
    internal SelfSignedServer()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var request = new CertificateRequest("CN=localhost", key, HashAlgorithmName.SHA256);
        var names = new SubjectAlternativeNameBuilder();
        names.AddDnsName("localhost");
        request.CertificateExtensions.Add(names.Build());
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(certificateAuthority: true, hasPathLengthConstraint: false, 0, critical: true));
        var now = TimeProvider.System.GetUtcNow();
        Certificate = request.CreateSelfSigned(now.AddMinutes(-5), now.AddHours(1));
        AuthorityPath = Path.Combine(_directory.FullName, "authority.pem");
        File.WriteAllText(AuthorityPath, Certificate.ExportCertificatePem());
    }

    /// <summary>Gets the certificate with its private key.</summary>
    internal X509Certificate2 Certificate { get; }

    /// <summary>Gets the file holding the public certificate.</summary>
    internal string AuthorityPath { get; }

    /// <summary>Gets a directory that is deleted with the certificate.</summary>
    internal string WorkingDirectory => _directory.FullName;

    /// <summary>Creates a client that validates the server against the issued certificate.</summary>
    internal HttpClient CreateClient(Uri address) => new(CreateHandler(), disposeHandler: true) { BaseAddress = address };

    /// <summary>Creates a handler that validates the server against the issued certificate.</summary>
    internal HttpMessageHandler CreateHandler()
    {
        var policy = new X509ChainPolicy { TrustMode = X509ChainTrustMode.CustomRootTrust, RevocationMode = X509RevocationMode.NoCheck };
        policy.CustomTrustStore.Add(Certificate);
        return new SocketsHttpHandler { SslOptions = new SslClientAuthenticationOptions { CertificateChainPolicy = policy } };
    }

    /// <inheritdoc />
    public void Dispose()
    {
        Certificate.Dispose();
        _directory.Delete(recursive: true);
    }
}
