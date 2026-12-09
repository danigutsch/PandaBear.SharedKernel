using System.Net.Security;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace SharedKernel.Inventory.Tool;

/// <summary>Applies an optional controller-owned root bundle while retaining framework TLS identity checks.</summary>
internal sealed class ApplianceCertificateTrust : IDisposable
{
    private SocketsHttpHandler? handler;
    private readonly X509Certificate2Collection roots = [];

    private ApplianceCertificateTrust() { }

    /// <summary>Gets the handler that performs certificate path, hostname, server-auth and validity checks.</summary>
    internal HttpMessageInvoker? Invoker { get; private set; }

    /// <summary>Uses the default platform trust store or the supplied PEM file.</summary>
    /// <exception cref="InvalidDataException">The explicit bundle did not provide trust anchors.</exception>
    internal static ApplianceCertificateTrust Open(string? bundle)
    {
        var trust = new ApplianceCertificateTrust();
        if (bundle is null)
        {
            return trust;
        }

        try
        {
            trust.roots.ImportFromPemFile(bundle);
            if (trust.roots.Count == 0)
            {
                throw new InvalidDataException("The configured CA bundle contains no trust anchors.");
            }

            var policy = new X509ChainPolicy { TrustMode = X509ChainTrustMode.CustomRootTrust, RevocationMode = X509RevocationMode.NoCheck, DisableCertificateDownloads = true };
            policy.ApplicationPolicy.Add(new Oid("1.3.6.1.5.5.7.3.1"));
            policy.CustomTrustStore.AddRange(trust.roots);
            trust.handler = new SocketsHttpHandler { SslOptions = new SslClientAuthenticationOptions { CertificateChainPolicy = policy } };
            trust.Invoker = new HttpMessageInvoker(trust.handler, disposeHandler: false);
            return trust;
        }
        catch
        {
            trust.Dispose();
            throw;
        }
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        Invoker?.Dispose();
        handler?.Dispose();
        foreach (var certificate in roots)
        {
            certificate.Dispose();
        }
    }
}
