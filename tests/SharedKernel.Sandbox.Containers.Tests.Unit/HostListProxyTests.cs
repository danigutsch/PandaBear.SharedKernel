namespace SharedKernel.Sandbox.Containers.Tests.Unit;

/// <summary>Guards the proxy that another package gives a container of its own: the same list of hosts as a restore command has, and the same network.</summary>
public sealed class HostListProxyTests
{
    [Fact]
    public async Task A_container_reaches_a_listed_host_through_the_proxy_and_a_refusal_is_kept()
    {
        // Arrange
        using var client = new ProxyClient();
        await using var proxy = HostListProxy.Start(["api.example.org"], client.Upstream("8.8.8.8"));

        // Act
        var allowed = await ProxyClient.Send(proxy.Port, ProxyClient.Connect("api.example.org:443"), "ping");
        var refused = await ProxyClient.Send(proxy.Port, ProxyClient.Connect("other.example.org:443"));

        // Assert
        allowed.ShouldBe("HTTP/1.1 200 Connection established\r\n\r\nhello ping");
        refused.ShouldStartWith("HTTP/1.1 403 Forbidden", StringComparison.Ordinal);
        proxy.Denials.ShouldBe([new SandboxDenial("other.example.org:443", "The host is not on the list.")]);
    }

    [Fact]
    public async Task The_network_and_the_variables_of_the_container_lead_to_the_port_of_the_proxy_only()
    {
        // Arrange
        await using var proxy = HostListProxy.Start(["api.example.org"]);

        // Act
        var network = proxy.PodmanNetwork;
        var variables = proxy.Variables;

        // Assert
        proxy.Port.ShouldBeGreaterThan(0);
        network.ShouldBe($"pasta:--splice-only,-T,{proxy.Port}");
        variables.Keys.Order(StringComparer.Ordinal).ToArray().ShouldBe(["HTTPS_PROXY", "HTTP_PROXY", "http_proxy", "https_proxy"]);
        variables.Values.Distinct().ToArray().ShouldBe([$"http://127.0.0.1:{proxy.Port}"]);
    }

    [Theory]
    [InlineData("api.example.org", true)]
    [InlineData("a.b-c.example", true)]
    [InlineData("localhost", false)]
    [InlineData("8.8.8.8", false)]
    [InlineData("*.example.org", false)]
    [InlineData("api.example.org:443", false)]
    [InlineData("https://api.example.org", false)]
    [InlineData("", false)]
    public void A_host_is_a_name_without_a_port_or_a_wildcard(string host, bool expected)
    {
        // Arrange
        var name = host;

        // Act
        var isHostName = HostListProxy.IsHostName(name);

        // Assert
        isHostName.ShouldBe(expected);
    }

    [Fact]
    public void A_list_with_something_that_is_not_a_host_name_starts_no_proxy()
    {
        // Arrange
        string[] hosts = ["api.example.org", "10.0.0.1"];

        // Act
        Action start = () => HostListProxy.Start(hosts);

        // Assert
        start.ShouldThrow<ArgumentException>().Message.ShouldStartWith("A host to reach is a DNS name such as api.example.org, not an address, and without a port or a wildcard.", StringComparison.Ordinal);
    }
}
