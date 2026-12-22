namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves a link that is pinned to an address: the connection goes there without DNS, while the server name, the certificate and the Host header stay the URL's host.</summary>
public sealed class EndpointLinkAddressTests
{
    private const string Name = "app.example.test";

    [Fact]
    public async Task A_pinned_link_is_dialed_at_its_address_and_validated_against_its_own_name()
    {
        // Arrange
        using var f = new EndpointsFixture();
        using var pki = new EndpointPki("Lab CA", f.Now);
        using var server = new HttpsEndpoint(pki.Issue(f.Now.AddDays(-1), f.Now.AddDays(40), Name), "service ready");
        f.Write("pki/ca.pem", pki.AuthorityPem);

        // Act
        var result = await f.Run("links", EndpointDeclarations.PinnedLink(server.Port));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(0, result.Output);
        result.Output.ShouldContain($"OK https://{Name}:{server.Port}/alive: no hop off example.test (connected to 127.0.0.1)", StringComparison.Ordinal);
        server.ServerNames.ShouldHaveSingleItem().ShouldBe(Name);
        server.Requests.ShouldHaveSingleItem().ShouldContain($"Host: {Name}:{server.Port}", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_pinned_link_whose_certificate_names_another_host_fails_and_never_sends_a_request()
    {
        // Arrange
        using var f = new EndpointsFixture();
        using var pki = new EndpointPki("Lab CA", f.Now);
        using var server = new HttpsEndpoint(pki.Issue(f.Now.AddDays(-1), f.Now.AddDays(40), "other.example.test"), "service ready");
        f.Write("pki/ca.pem", pki.AuthorityPem);

        // Act
        var result = await f.Run("links", EndpointDeclarations.PinnedLink(server.Port));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("unreachable", StringComparison.Ordinal);
        server.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_pinned_link_whose_certificate_comes_from_an_undeclared_authority_fails()
    {
        // Arrange
        using var f = new EndpointsFixture();
        using var declared = new EndpointPki("Lab CA", f.Now);
        using var stranger = new EndpointPki("Stranger CA", f.Now);
        using var server = new HttpsEndpoint(stranger.Issue(f.Now.AddDays(-1), f.Now.AddDays(40), Name), "service ready");
        f.Write("pki/ca.pem", declared.AuthorityPem);

        // Act
        var result = await f.Run("links", EndpointDeclarations.PinnedLink(server.Port));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        server.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_pinned_link_that_answers_without_its_marker_fails_by_name()
    {
        // Arrange
        using var f = new EndpointsFixture();
        using var pki = new EndpointPki("Lab CA", f.Now);
        using var server = new HttpsEndpoint(pki.Issue(f.Now.AddDays(-1), f.Now.AddDays(40), Name), "an ingress error page");
        f.Write("pki/ca.pem", pki.AuthorityPem);

        // Act
        var result = await f.Run("links", EndpointDeclarations.PinnedLink(server.Port));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("the body does not contain the declared marker 'ready'", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("not-an-address")]
    [InlineData("0.0.0.0")]
    [InlineData("\"::\"")]
    [InlineData("\"fe80::1%eth0\"")]
    [InlineData("app.example.test")]
    public async Task An_address_that_is_not_one_literal_address_is_refused_before_any_connection(string address)
    {
        // Arrange
        using var f = new EndpointsFixture();

        // Act
        var result = await f.Run("links", EndpointDeclarations.Links($"    - url: https://{Name}/alive\n      address: {address}"));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain("Invalid endpoints declaration", StringComparison.Ordinal);
    }

    [Fact]
    public async Task One_host_and_port_cannot_be_pinned_to_two_addresses_but_may_be_pinned_twice_to_one()
    {
        // Arrange
        using var f = new EndpointsFixture();
        var site = new EndpointLinkSite();
        site.Answer($"https://{Name}/one", 200, "ok");
        site.Answer($"https://{Name}/two", 200, "ok");
        f.Transport = site.Open;

        // Act
        var conflict = await f.Run("links", EndpointDeclarations.Links($"    - url: https://{Name}/one\n      address: 192.0.2.1\n    - url: https://{Name}/two\n      address: 192.0.2.2"));

        // Assert
        conflict.ShouldNotLeakSecrets();
        conflict.ExitCode.ShouldBe(2);
        conflict.Output.ShouldContain("One host and port is connected to one address.", StringComparison.Ordinal);
        var agreed = await f.Run("links", EndpointDeclarations.Links($"    - url: https://{Name}/one\n      address: 192.0.2.1\n    - url: https://{Name}/two\n      address: 192.0.2.1"));
        agreed.ShouldNotLeakSecrets();
        agreed.ExitCode.ShouldBe(0, agreed.Output);
    }

    [Fact]
    public async Task A_host_that_is_not_pinned_is_resolved_as_usual_while_a_pinned_one_in_the_same_declaration_is_not()
    {
        // Arrange
        using var f = new EndpointsFixture();
        using var pki = new EndpointPki("Lab CA", f.Now);
        using var pinned = new HttpsEndpoint(pki.Issue(f.Now.AddDays(-1), f.Now.AddDays(40), "app.localhost"), "ready");
        using var plain = new HttpsEndpoint(pki.Issue(f.Now.AddDays(-1), f.Now.AddDays(40), "localhost"), "ready");
        f.Write("pki/ca.pem", pki.AuthorityPem);
        var declaration = EndpointDeclarations.Links($"    - url: https://app.localhost:{pinned.Port}/alive\n      address: 127.0.0.1\n      marker: ready\n    - url: https://localhost:{plain.Port}/alive\n      marker: ready", "\n  trust: pki/ca.pem").Replace("domain: example.test", "domain: localhost", StringComparison.Ordinal);

        // Act
        var result = await f.Run("links", declaration);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(0, result.Output);
        result.Output.ShouldContain("(connected to 127.0.0.1)", StringComparison.Ordinal);
        pinned.Requests.ShouldHaveSingleItem();
        plain.Requests.ShouldHaveSingleItem();
    }

    [Fact]
    public async Task Without_a_declared_bundle_a_private_authority_is_not_trusted_even_through_a_pin()
    {
        // Arrange
        using var f = new EndpointsFixture();
        using var pki = new EndpointPki("Lab CA", f.Now);
        using var server = new HttpsEndpoint(pki.Issue(f.Now.AddDays(-1), f.Now.AddDays(40), Name), "ready");

        // Act
        var result = await f.Run("links", EndpointDeclarations.Links($"    - url: https://{Name}:{server.Port}/alive\n      address: 127.0.0.1"));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("unreachable", StringComparison.Ordinal);
        server.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_host_that_is_not_pinned_and_refuses_the_connection_is_unreachable()
    {
        // Arrange
        using var f = new EndpointsFixture();
        int port;
        using (var closed = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0))
        {
            closed.Start();
            port = ((System.Net.IPEndPoint)closed.LocalEndpoint).Port;
        }

        var declaration = EndpointDeclarations.Links($"    - url: https://localhost:{port}/alive\n    - url: https://app.localhost:{port}/alive\n      address: 127.0.0.1").Replace("domain: example.test", "domain: localhost", StringComparison.Ordinal);

        // Act
        var result = await f.Run("links", declaration);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("FAIL https://localhost:", StringComparison.Ordinal);
        result.Output.ShouldContain("FAIL https://app.localhost:", StringComparison.Ordinal);
    }
}
