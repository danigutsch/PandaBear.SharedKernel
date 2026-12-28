using System.Net;
using System.Net.Sockets;
using System.Text;
using SharedKernel.Sandbox.Containers;

namespace SharedKernel.AI.Agents.Mcp.Tests.Unit;

/// <summary>Guards the proxy of a server in a container with hosts: the connection shows what it refused, and ends it.</summary>
public sealed class McpConnectionProxyTests
{
    [Fact]
    public async Task A_connection_shows_what_its_proxy_refused_and_ends_the_proxy()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await using var server = new InProcessServer();
        var proxy = HostListProxy.Start(["api.example.org"]);
        var connection = await server.Connect(proxy: proxy);
        using var client = new TcpClient();
        await client.ConnectAsync(IPAddress.Loopback, proxy.Port, ct);
        await client.GetStream().WriteAsync(Encoding.ASCII.GetBytes("CONNECT other.example.org:443 HTTP/1.1\r\n\r\n"), ct);
        using var reader = new StreamReader(client.GetStream(), Encoding.ASCII);
        var answer = await reader.ReadToEndAsync(ct);

        // Act
        var denials = connection.Denials;
        await connection.DisposeAsync();
        using var late = new TcpClient();
        Func<Task> connect = async () => await late.ConnectAsync(IPAddress.Loopback, proxy.Port, ct);

        // Assert
        answer.ShouldStartWith("HTTP/1.1 403 Forbidden", StringComparison.Ordinal);
        denials.ShouldBe([new SandboxDenial("other.example.org:443", "The host is not on the list.")]);
        await connect.ShouldThrow<SocketException>();
    }

    [Fact]
    public async Task A_connection_without_a_proxy_has_no_refusals()
    {
        // Arrange
        await using var server = new InProcessServer();
        await using var connection = await server.Connect();

        // Act
        var denials = connection.Denials;

        // Assert
        denials.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_container_that_does_not_start_fails_the_connection()
    {
        // Arrange
        var settings = new McpServerSettings("docs")
        {
            Container = new McpContainer("localhost/shared-kernel-no-such-image:0") { Hosts = ["api.example.org"] },
            TimeLimit = TimeSpan.FromSeconds(20),
        };

        // Act
        Func<Task> open = async () => await McpConnection.Open(settings, TestContext.Current.CancellationToken);

        // Assert
        var exception = await open.ShouldThrow<McpConnectionException>();
        exception.Message.ShouldStartWith("The server docs (image localhost/shared-kernel-no-such-image:0)", StringComparison.Ordinal);
    }
}
