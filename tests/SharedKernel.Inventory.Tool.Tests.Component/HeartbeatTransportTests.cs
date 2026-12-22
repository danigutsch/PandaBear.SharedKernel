using System.Net;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves that a pinned address is dialled whatever the host resolves to, that redirects are not followed and that a refused connection is an ordinary failure.</summary>
public sealed class HeartbeatTransportTests
{
    [Fact]
    public async Task A_pinned_address_is_dialled_instead_of_resolving_the_host()
    {
        // Arrange
        await using var responder = new LoopbackResponder(204);
        using var handler = HeartbeatTransport.Open(IPAddress.Loopback);
        using var http = new HttpClient(handler, disposeHandler: false);

        // WHY: The listener only answers its own host name, so the request keeps the unresolvable host in its URL and presents the listener's name in the Host header.
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri($"http://pinned.example.test:{responder.Port}/probe")) { Content = new ByteArrayContent([]) };
        request.Headers.Host = $"127.0.0.1:{responder.Port}";

        // Act
        using var response = await http.SendAsync(request, TestContext.Current.CancellationToken);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task A_redirect_is_returned_and_not_followed()
    {
        // Arrange
        await using var responder = new LoopbackResponder(302, "http://127.0.0.1:1/elsewhere");
        using var handler = HeartbeatTransport.Open(null);
        using var http = new HttpClient(handler, disposeHandler: false);

        // Act
        using var response = await http.PostAsync(new Uri($"http://127.0.0.1:{responder.Port}/probe"), new ByteArrayContent([]), TestContext.Current.CancellationToken);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Found);
    }

    [Fact]
    public async Task A_refused_connection_to_a_pinned_address_is_an_ordinary_request_failure()
    {
        // Arrange
        int port;
        await using (var responder = new LoopbackResponder(204))
        {
            port = responder.Port;
        }

        using var handler = HeartbeatTransport.Open(IPAddress.Loopback);
        using var http = new HttpClient(handler, disposeHandler: false);

        // Act, Assert
        await new Func<Task>(async () => await http.PostAsync(new Uri($"http://pinned.example.test:{port}/probe"), new ByteArrayContent([]), TestContext.Current.CancellationToken)).ShouldThrow<HttpRequestException>();
    }
}
