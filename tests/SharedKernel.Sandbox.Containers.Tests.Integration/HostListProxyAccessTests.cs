namespace SharedKernel.Sandbox.Containers.Tests.Integration;

/// <summary>Guards the proxy for a container that another caller starts: with its network and its variables, a real container reaches the proxy and nothing else.</summary>
public sealed class HostListProxyAccessTests
{
    private const string Script = """
        ls /sys/class/net
        nslookup example.com > /dev/null 2>&1 || echo no name
        nc -w 2 1.1.1.1 443 < /dev/null 2> /dev/null && echo reached an address
        port=${HTTPS_PROXY##*:}
        (printf 'CONNECT example.com:443 HTTP/1.1\r\n\r\n'; sleep 1) | nc -w 5 127.0.0.1 "$port" | tr -d '\r' | head -n 1
        """;

    [Fact(SkipType = typeof(Podman), SkipUnless = nameof(Podman.IsAvailable), Skip = Podman.MissingReason)]
    public async Task A_container_with_the_network_of_the_proxy_reaches_only_the_proxy_which_refuses_what_is_not_listed()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await new PodmanSandbox().Prepare(Box.Image, ct);
        await using var proxy = HostListProxy.Start(["packages.example.org"]);
        string[] arguments =
        [
            "run", "--rm", "--pull=never", "--http-proxy=false", $"--network={proxy.PodmanNetwork}",
            .. proxy.Variables.Select(static variable => $"--env={variable.Key}={variable.Value}"), Box.Image, "sh", "-c", Script,
        ];

        // Act
        var output = await Podman.Run(arguments, ct);

        // Assert
        output.ShouldBe("lo\nno name\nHTTP/1.1 403 Forbidden\n");
        proxy.Denials.ShouldBe([new SandboxDenial("example.com:443", "The host is not on the list.")]);
    }
}
