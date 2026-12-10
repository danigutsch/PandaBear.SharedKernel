using System.Net;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves that a declared address is dialled whatever the host resolves to, that no address leaves the host to be resolved, and that the system trust with online revocation is kept.</summary>
public sealed class RecoveryTransportTests
{
    [Fact]
    public async Task A_declared_address_is_dialled_instead_of_resolving_the_declared_host()
    {
        var (listener, port) = LoopbackHttpListener.Start();
        using (listener)
        {
            var serving = Task.Run(async () =>
            {
                var context = await listener.GetContextAsync();
                context.Response.StatusCode = 204;
                context.Response.Close();
            }, TestContext.Current.CancellationToken);
            using var handler = RecoveryTransport.Open(new Uri($"http://pinned.example.test:{port}"), IPAddress.Loopback);
            using var http = new HttpClient(handler, disposeHandler: false);
            using var request = new HttpRequestMessage(HttpMethod.Get, new Uri($"http://pinned.example.test:{port}/probe"));
            request.Headers.Host = $"127.0.0.1:{port}";
            using var response = await http.SendAsync(request, TestContext.Current.CancellationToken);
            response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
            await serving;
        }
    }

    [Fact]
    public async Task Without_a_declared_address_the_host_is_resolved_and_not_dialled_at_a_pin()
    {
        var (listener, port) = LoopbackHttpListener.Start();
        using (listener)
        {
            using var handler = RecoveryTransport.Open(new Uri($"http://pinned.example.test:{port}"), null);
            handler.ShouldBeOfType<HttpClientHandler>();
            using var http = new HttpClient(handler, disposeHandler: false);
            await new Func<Task>(() => http.GetAsync(new Uri($"http://pinned.example.test:{port}/probe"), TestContext.Current.CancellationToken)).ShouldThrow<HttpRequestException>();
        }
    }

    [Fact]
    public void The_pinned_transport_validates_against_the_system_trust_with_online_revocation_and_follows_no_redirect()
    {
        using var handler = RecoveryTransport.Open(new Uri("https://auth.test"), IPAddress.Loopback);
        var sockets = (SocketsHttpHandler)handler;
        sockets.SslOptions.CertificateRevocationCheckMode.ShouldBe(System.Security.Cryptography.X509Certificates.X509RevocationMode.Online);
        sockets.SslOptions.CertificateChainPolicy.ShouldBeNull();
        sockets.AllowAutoRedirect.ShouldBeFalse();
        sockets.UseProxy.ShouldBeFalse();
        sockets.UseCookies.ShouldBeFalse();
    }
}
