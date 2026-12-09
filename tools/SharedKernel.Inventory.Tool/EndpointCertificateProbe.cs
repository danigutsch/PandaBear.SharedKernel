using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;

namespace SharedKernel.Inventory.Tool;

/// <summary>Completes one TLS handshake with an endpoint and keeps the certificate that it presents. It sends no application data.</summary>
internal static class EndpointCertificateProbe
{
    /// <summary>Connects, sends the declared name as the server name and reads the presented chain.</summary>
    /// <param name="target">The endpoint.</param>
    /// <param name="deadline">How long the connection and the handshake may take together.</param>
    /// <param name="ct">Cancels the probe.</param>
    internal static async Task<EndpointCertificateObservation> Observe(EndpointCertificateTarget target, TimeSpan deadline, CancellationToken ct)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(deadline);
        var seen = new EndpointPresentedCertificate();
        try
        {
            using var client = new TcpClient { NoDelay = true };
            await client.ConnectAsync(target.Host, target.Port, limit.Token).ConfigureAwait(false);
            using var tls = new SslStream(client.GetStream(), leaveInnerStreamOpen: false);
            await tls.AuthenticateAsClientAsync(new SslClientAuthenticationOptions
            {
                TargetHost = target.Name,
                CertificateRevocationCheckMode = X509RevocationMode.NoCheck,
                RemoteCertificateValidationCallback = (_, certificate, chain, errors) =>
                {
                    seen.Keep(certificate, chain, errors);
                    return errors == SslPolicyErrors.None;
                }
            }, limit.Token).ConfigureAwait(false);
        }
        catch (AuthenticationException) when (seen.Leaf is not null)
        {
            // The validation callback refused the certificate after it was kept: each fault is judged and named apart from the handshake.
        }
        catch (Exception ex) when (ex is SocketException or IOException or AuthenticationException or OperationCanceledException && !ct.IsCancellationRequested)
        {
            return EndpointCertificateObservation.Unreachable(ex is OperationCanceledException ? "no answer within the deadline" : ex.GetType().Name + (ex.InnerException is { } inner ? " (" + inner.GetType().Name + ")" : string.Empty));
        }

        return seen.Leaf is null ? EndpointCertificateObservation.Unreachable("the endpoint presented no certificate") : new(seen.Leaf, seen.Others, seen.Covered, null);
    }
}
