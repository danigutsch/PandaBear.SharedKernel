#pragma warning disable ASPIRECERTIFICATES001 // Aspire marks its certificate API as experimental.
using System.Collections.Immutable;
using System.Security.Cryptography.X509Certificates;
using Aspire.Hosting;

namespace SharedKernel.Aspire.Hosting.Tests.Component;

/// <summary>Stands in for the development certificates of the machine, so a test decides whether HTTPS is available.</summary>
/// <param name="useForHttps">Whether a trusted certificate can serve HTTPS.</param>
internal sealed class FakeDeveloperCertificates(bool useForHttps) : IDeveloperCertificateService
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
