using System.Net;

namespace SharedKernel.Sandbox.Containers.Tests.Unit;

/// <summary>Guards the proxy of a restore command: a tunnel only to port 443 of a listed host at a public address, and a record of everything else.</summary>
public sealed class RestoreProxyTests
{
    private const string Established = "HTTP/1.1 200 Connection established\r\n\r\n";
    private const string Forbidden = "HTTP/1.1 403 Forbidden\r\nContent-Length: 0\r\nConnection: close\r\n\r\n";

    [Theory]
    [InlineData("api.example.org:443")]
    [InlineData("API.Example.ORG:443")]
    [InlineData("api.example.org.:443")]
    public async Task A_listed_host_gets_a_tunnel_that_carries_both_directions(string authority)
    {
        // Arrange
        using var client = new ProxyClient();
        await using var proxy = RestoreProxy.Start(["Api.Example.org"], client.Upstream("10.0.0.1", "8.8.8.8"));

        // Act
        var answer = await ProxyClient.Send(proxy, ProxyClient.Connect(authority), "ping");

        // Assert
        answer.ShouldBe(Established + "hello ping");
        client.Resolved.ShouldBe(["api.example.org"]);
        client.Connected.ShouldBe([new IPEndPoint(IPAddress.Parse("8.8.8.8"), 443)]);
        proxy.Denials.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("CONNECT other.example.org:443 HTTP/1.1", "other.example.org:443", "The host is not on the list.")]
    [InlineData("CONNECT api.example.org.evil.test:443 HTTP/1.1", "api.example.org.evil.test:443", "The host is not on the list.")]
    [InlineData("CONNECT 8.8.8.8:443 HTTP/1.1", "8.8.8.8:443", "The host is not on the list.")]
    [InlineData("CONNECT [::1]:443 HTTP/1.1", "[::1]:443", "The host is not on the list.")]
    [InlineData("CONNECT api.example.org:80 HTTP/1.1", "api.example.org:80", "Only port 443 is allowed.")]
    [InlineData("CONNECT api.example.org:4430 HTTP/1.1", "api.example.org:4430", "Only port 443 is allowed.")]
    [InlineData("CONNECT api.example.org HTTP/1.1", "api.example.org", "Only port 443 is allowed.")]
    [InlineData("CONNECT :443 HTTP/1.1", ":443", "Only port 443 is allowed.")]
    [InlineData("GET http://api.example.org/ HTTP/1.1", "GET http://api.example.org/ HTTP/1.1", "Only tunnels (CONNECT) are allowed.")]
    [InlineData("connect api.example.org:443 HTTP/1.1", "connect api.example.org:443 HTTP/1.1", "Only tunnels (CONNECT) are allowed.")]
    [InlineData("CONNECT api.example.org:443", "CONNECT api.example.org:443", "Only tunnels (CONNECT) are allowed.")]
    public async Task Everything_else_is_refused_and_kept_without_a_connection(string line, string target, string reason)
    {
        // Arrange
        using var client = new ProxyClient();
        await using var proxy = RestoreProxy.Start(["api.example.org"], client.Upstream("8.8.8.8"));

        // Act
        var answer = await ProxyClient.Send(proxy, line + "\r\n\r\n");

        // Assert
        answer.ShouldBe(Forbidden);
        proxy.Denials.ShouldBe([new SandboxDenial(target, reason)]);
        client.Resolved.ShouldBeEmpty();
        client.Connected.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("127.0.0.1")]
    [InlineData("10.0.0.5", "192.168.1.1")]
    [InlineData("169.254.169.254")]
    [InlineData("::1")]
    public async Task A_listed_host_that_only_has_private_addresses_is_refused(params string[] addresses)
    {
        // Arrange
        using var client = new ProxyClient();
        await using var proxy = RestoreProxy.Start(["api.example.org"], client.Upstream(addresses));

        // Act
        var answer = await ProxyClient.Send(proxy, ProxyClient.Connect("api.example.org:443"));

        // Assert
        answer.ShouldBe(Forbidden);
        proxy.Denials.ShouldBe([new SandboxDenial("api.example.org:443", "The host has only addresses of private networks or of this machine.")]);
        client.Connected.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("\r\n\r\n")]
    [InlineData("\r\nCONNECT api.example.org:443 HTTP/1.1\r\n\r\n")]
    public async Task A_request_that_starts_with_an_empty_line_is_refused_as_one(string request)
    {
        // Arrange
        using var client = new ProxyClient();
        await using var proxy = RestoreProxy.Start(["api.example.org"], client.Upstream("8.8.8.8"));

        // Act
        var answer = await ProxyClient.Send(proxy, request);

        // Assert
        answer.ShouldBe(Forbidden);
        proxy.Denials.ShouldBe([new SandboxDenial(string.Empty, "Only tunnels (CONNECT) are allowed.")]);
    }

    [Fact]
    public async Task Only_the_first_line_of_a_request_decides()
    {
        // Arrange
        using var client = new ProxyClient();
        await using var proxy = RestoreProxy.Start(["api.example.org"], client.Upstream("8.8.8.8"));

        // Act
        var answer = await ProxyClient.Send(proxy, "CONNECT other.test:443 HTTP/1.1\r\nHost: api.example.org:443\r\nX: CONNECT api.example.org:443 HTTP/1.1\r\n\r\n");

        // Assert
        answer.ShouldBe(Forbidden);
        proxy.Denials.ShouldBe([new SandboxDenial("other.test:443", "The host is not on the list.")]);
    }

    [Fact]
    public async Task The_network_of_this_machine_resolves_names_and_connects()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        using var host = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0);
        host.Start();
        var address = (IPEndPoint)host.LocalEndpoint;

        // Act
        var addresses = await RestoreUpstream.Network.Resolve("localhost", ct);
        await using var stream = await RestoreUpstream.Network.Connect(address, ct);
        using var accepted = await host.AcceptTcpClientAsync(ct);
        await accepted.GetStream().WriteAsync("hi"u8.ToArray(), ct);
        var buffer = new byte[2];
        await stream.ReadExactlyAsync(buffer, ct);
        host.Stop();
        Func<Task> refused = async () => await RestoreUpstream.Network.Connect(address, ct);

        // Assert
        addresses.ShouldContain(IPAddress.Loopback);
        buffer.ShouldBe("hi"u8.ToArray());
        await refused.ShouldThrow<System.Net.Sockets.SocketException>();
    }

    [Fact]
    public async Task A_listed_host_that_cannot_be_reached_is_a_failure_and_no_refusal()
    {
        // Arrange
        using var client = new ProxyClient();
        await using var proxy = RestoreProxy.Start(["api.example.org"], client.Upstream());

        // Act
        var answer = await ProxyClient.Send(proxy, ProxyClient.Connect("api.example.org:443"));

        // Assert
        answer.ShouldBe("HTTP/1.1 502 Bad Gateway\r\nContent-Length: 0\r\nConnection: close\r\n\r\n");
        proxy.Denials.ShouldBeEmpty();
    }

    [Fact]
    public async Task The_same_refusal_is_kept_once_and_its_text_is_short_and_plain()
    {
        // Arrange
        using var client = new ProxyClient();
        await using var proxy = RestoreProxy.Start(["api.example.org"], client.Upstream("8.8.8.8"));
        var lengthy = new string('a', 300) + ".test:443";

        // Act
        await ProxyClient.Send(proxy, ProxyClient.Connect("other.test:443"));
        await ProxyClient.Send(proxy, ProxyClient.Connect("other.test:443"));
        await ProxyClient.Send(proxy, ProxyClient.Connect(lengthy));
        await ProxyClient.Send(proxy, "CONNECT bad\u0001\tname.test:443 HTTP/1.1\r\n\r\n");

        // Assert
        proxy.Denials.Count.ShouldBe(3);
        proxy.Denials[0].Target.ShouldBe("other.test:443");
        proxy.Denials[1].Target.ShouldBe(new string('a', RestoreProxy.MostTarget));
        proxy.Denials[2].Target.ShouldBe("bad??name.test:443");
        RestoreProxy.MostTarget.ShouldBe(200);
    }

    [Fact]
    public async Task At_most_a_hundred_refusals_are_kept()
    {
        // Arrange
        using var client = new ProxyClient();
        await using var proxy = RestoreProxy.Start(["api.example.org"], client.Upstream("8.8.8.8"));

        // Act
        for (var index = 0; index < RestoreProxy.MostDenials + 5; index++)
        {
            await ProxyClient.Send(proxy, ProxyClient.Connect($"host{index}.test:443"));
        }

        // Assert
        proxy.Denials.Count.ShouldBe(100);
        proxy.Denials[^1].Target.ShouldBe("host99.test:443");
    }

    [Fact]
    public async Task A_request_whose_head_is_too_long_gets_no_answer()
    {
        // Arrange
        using var client = new ProxyClient();
        await using var proxy = RestoreProxy.Start(["api.example.org"], client.Upstream("8.8.8.8"));

        // Act
        var answer = await ProxyClient.Send(proxy, "CONNECT api.example.org:443 HTTP/1.1\r\nX: " + new string('x', RestoreProxy.MostHead));

        // Assert
        answer.ShouldBeEmpty();
        client.Connected.ShouldBeEmpty();
        RestoreProxy.MostHead.ShouldBe(8192);
    }

    [Fact]
    public async Task A_proxy_that_ended_takes_no_connection()
    {
        // Arrange
        using var client = new ProxyClient();
        var proxy = RestoreProxy.Start(["api.example.org"], client.Upstream("8.8.8.8"));
        await proxy.DisposeAsync();

        // Act
        Func<Task> send = async () => await ProxyClient.Send(proxy, ProxyClient.Connect("api.example.org:443"));

        // Assert
        await send.ShouldThrow<System.Net.Sockets.SocketException>();
    }
}
