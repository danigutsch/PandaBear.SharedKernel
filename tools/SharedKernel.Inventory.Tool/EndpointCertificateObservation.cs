using System.Security.Cryptography.X509Certificates;

namespace SharedKernel.Inventory.Tool;

/// <summary>What an endpoint presented in one TLS handshake; the handshake is accepted whatever it shows, so each fault is judged and named apart.</summary>
/// <param name="Certificate">The certificate that the endpoint presented, or <see langword="null"/> when there was none.</param>
/// <param name="Intermediates">The other certificates that the endpoint presented.</param>
/// <param name="NameCovered">Whether the certificate covers the declared name.</param>
/// <param name="Failure">Why no certificate was seen, or <see langword="null"/>.</param>
internal sealed record EndpointCertificateObservation(X509Certificate2? Certificate, IReadOnlyList<X509Certificate2> Intermediates, bool NameCovered, string? Failure)
{
    /// <summary>Creates the observation of an endpoint that did not complete a handshake.</summary>
    internal static EndpointCertificateObservation Unreachable(string reason) => new(null, [], false, reason);
}
