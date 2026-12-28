using System.Globalization;
using System.Net;
using System.Net.Sockets;

namespace SharedKernel.Sandbox.Containers.Tests.Integration;

/// <summary>Guards the network of a restore command in a real container: nothing but the proxy is reachable, and the proxy only opens what is on the list.</summary>
public sealed class RestoreAccessTests
{
    private const string Tunnel = """
        port=${HTTPS_PROXY##*:}
        (printf 'CONNECT %s HTTP/1.1\r\n\r\n' "$TARGET"; sleep 1) | nc -w 5 127.0.0.1 "$port" | tr -d '\r'
        """;

    [Fact(SkipType = typeof(Podman), SkipUnless = nameof(Podman.IsAvailable), Skip = Podman.MissingReason)]
    public async Task A_restore_command_resolves_no_name()
    {
        // Arrange
        using var box = new Box();

        // Act
        var result = await box.Run(box.Restore("ls /sys/class/net; nslookup example.com > /dev/null 2>&1 || echo no name"), TestContext.Current.CancellationToken);

        // Assert
        result.Output.Text.ShouldBe("lo\nno name\n");
    }

    [Fact(SkipType = typeof(Podman), SkipUnless = nameof(Podman.IsAvailable), Skip = Podman.MissingReason)]
    public async Task A_restore_command_reaches_no_address_directly_and_no_other_port_of_this_machine()
    {
        // Arrange
        using var box = new Box();
        using var service = new TcpListener(IPAddress.Loopback, 0);
        service.Start();
        var port = ((IPEndPoint)service.LocalEndpoint).Port.ToString(CultureInfo.InvariantCulture);
        const string Script = """
            for host in 1.1.1.1 169.254.1.2 host.containers.internal; do nc -w 2 "$host" 443 < /dev/null 2> /dev/null && echo "reached $host"; done
            nc -w 2 127.0.0.1 "$PORT" < /dev/null 2> /dev/null && echo "reached this machine"
            echo done
            """;

        // Act
        var result = await box.Run(box.Restore(Script) with { Variables = new Dictionary<string, string> { ["PORT"] = port } }, TestContext.Current.CancellationToken);

        // Assert
        result.Output.Text.ShouldBe("done\n");
        service.Pending().ShouldBeFalse();
    }

    [Fact(SkipType = typeof(Podman), SkipUnless = nameof(Podman.IsAvailable), Skip = Podman.MissingReason)]
    public async Task A_restore_command_reaches_a_listed_host_through_the_proxy()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        using var host = new TcpListener(IPAddress.Loopback, 0);
        host.Start();
        var greeting = Task.Run(
            async () =>
            {
                using var client = await host.AcceptTcpClientAsync(ct);
                await client.GetStream().WriteAsync("hello from the host\n"u8.ToArray(), ct);
            },
            ct);
        var resolved = new List<string>();
        var upstream = new RestoreUpstream(
            (name, _) =>
            {
                resolved.Add(name);
                return Task.FromResult<IPAddress[]>([IPAddress.Parse("8.8.8.8")]);
            },
            async (_, cancellationToken) =>
            {
                var client = new TcpClient();
                await client.ConnectAsync((IPEndPoint)host.LocalEndpoint, cancellationToken);
                return client.GetStream();
            });
        using var box = new Box { Sandbox = new PodmanSandbox { Upstream = upstream } };
        var command = box.Restore(Tunnel) with { Variables = new Dictionary<string, string> { ["TARGET"] = "packages.example.org:443" } };

        // Act
        var result = await box.Run(command, ct);
        await greeting;

        // Assert
        result.Output.Text.ShouldBe("HTTP/1.1 200 Connection established\n\nhello from the host\n");
        result.Denials.ShouldBeEmpty();
        resolved.ShouldBe(["packages.example.org"]);
    }

    [Fact(SkipType = typeof(Podman), SkipUnless = nameof(Podman.IsAvailable), Skip = Podman.MissingReason)]
    public async Task A_host_that_is_not_listed_is_refused_and_reported()
    {
        // Arrange
        using var box = new Box();
        var command = box.Restore(Tunnel) with { Variables = new Dictionary<string, string> { ["TARGET"] = "example.com:443" } };

        // Act
        var result = await box.Run(command, TestContext.Current.CancellationToken);

        // Assert
        result.Output.Text.ShouldStartWith("HTTP/1.1 403 Forbidden\n", StringComparison.Ordinal);
        result.Denials.ShouldBe([new SandboxDenial("example.com:443", "The host is not on the list.")]);
    }

    [Fact(SkipType = typeof(Podman), SkipUnless = nameof(Podman.IsAvailable), Skip = Podman.MissingReason)]
    public async Task A_restore_command_keeps_changes_to_the_home_directory()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        using var box = new Box();

        // Act
        var result = await box.Run(box.Restore("echo packages > ~/cache"), ct);

        // Assert
        result.Succeeded.ShouldBeTrue();
        var cache = await File.ReadAllTextAsync(Path.Join(box.Home, "cache"), ct);
        cache.ShouldBe("packages\n");
    }
}
