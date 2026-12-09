using System.Net.Security;
using System.Security.Cryptography.X509Certificates;

namespace SharedKernel.Inventory.Tool;

/// <summary>What the validation callback of a handshake kept: the certificate the endpoint presented, the other certificates of its chain and whether the name matched.</summary>
internal sealed class EndpointPresentedCertificate
{
    /// <summary>Gets the certificate that the endpoint presented, or <see langword="null"/> when none was seen.</summary>
    internal X509Certificate2? Leaf { get; private set; }

    /// <summary>Gets the other certificates that the endpoint presented.</summary>
    internal List<X509Certificate2> Others { get; private set; } = [];

    /// <summary>Gets a value indicating whether the certificate covers the name that was asked for.</summary>
    internal bool Covered { get; private set; }

    /// <summary>Keeps copies of what the handshake presented, so that they outlive it.</summary>
    /// <param name="certificate">The presented certificate, or <see langword="null"/>.</param>
    /// <param name="chain">The chain that the platform built, or <see langword="null"/>.</param>
    /// <param name="errors">The platform's verdict, of which only the name and availability flags decide <see cref="Covered"/>.</param>
    internal void Keep(X509Certificate? certificate, X509Chain? chain, SslPolicyErrors errors)
    {
        if (certificate is null)
        {
            return;
        }

        Leaf = X509CertificateLoader.LoadCertificate(certificate.GetRawCertData());
        Others = chain is null ? [] : chain.ChainElements.Skip(1).Select(static element => X509CertificateLoader.LoadCertificate(element.Certificate.RawData)).ToList();
        Covered = (errors & (SslPolicyErrors.RemoteCertificateNameMismatch | SslPolicyErrors.RemoteCertificateNotAvailable)) == 0;
    }
}
