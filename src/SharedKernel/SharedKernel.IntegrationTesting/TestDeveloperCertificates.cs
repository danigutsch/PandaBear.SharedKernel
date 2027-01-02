using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography.X509Certificates;
using Aspire.Hosting;

namespace SharedKernel.IntegrationTesting;

/// <summary>Stands in for the development certificates of the machine, so a test decides whether HTTPS is available.</summary>
/// <param name="useForHttps">Whether a trusted certificate can serve HTTPS.</param>
[Experimental("ASPIRECERTIFICATES001")]
public sealed class TestDeveloperCertificates(bool useForHttps) : IDeveloperCertificateService
{
    /// <inheritdoc />
    public ImmutableList<X509Certificate2> Certificates => [];

    /// <inheritdoc />
    public bool SupportsContainerTrust => useForHttps;

    /// <inheritdoc />
    public bool UseForHttps => useForHttps;

    /// <inheritdoc />
    public bool TrustCertificate => useForHttps;
}
