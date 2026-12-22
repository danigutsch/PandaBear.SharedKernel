namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves the link checks against an in-memory site: every hop is one inspected GET, and a hop off the lab domain or onto an address fails by name.</summary>
public sealed class EndpointLinkTests
{
    private const string One = "    - url: https://app.example.test/start";

    [Fact]
    public async Task A_chain_that_stays_on_the_domain_passes_with_one_request_per_hop_and_none_followed_by_the_client()
    {
        // Arrange
        using var f = new EndpointsFixture();
        var site = new EndpointLinkSite();
        site.Redirect("https://app.example.test/start", 302, "/login");
        site.Redirect("https://app.example.test/login", 307, "https://auth.example.test/flow");
        site.Answer("https://auth.example.test/flow", 200, "sign in");
        f.Transport = site.Open;

        // Act
        var result = await f.Run("links", EndpointDeclarations.Links(One));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(0, result.Output);
        result.Output.ShouldContain("OK https://app.example.test/start: no hop off example.test", StringComparison.Ordinal);
        site.Requests.ShouldBe(["GET https://app.example.test/start", "GET https://app.example.test/login", "GET https://auth.example.test/flow"]);
        site.Agents.Distinct().ShouldHaveSingleItem().ShouldBe("inventory-endpoints-links/1");
        f.Transports.ShouldBe(1);
    }

    [Theory]
    [InlineData(404)]
    [InlineData(500)]
    public async Task An_error_answer_carries_no_location_and_so_is_not_this_checks_business(int status)
    {
        // Arrange
        using var f = new EndpointsFixture();
        var site = new EndpointLinkSite();
        site.Answer("https://app.example.test/start", status, "oops");
        f.Transport = site.Open;

        // Act, Assert
        var links = await f.Run("links", EndpointDeclarations.Links(One));
        links.ShouldNotLeakSecrets();
        links.ExitCode.ShouldBe(0);
    }

    [Theory]
    [InlineData("https://192.0.2.7/start", "the raw IP 192.0.2.7")]
    [InlineData("https://[2001:db8::1]/start", "the raw IP 2001:db8::1")]
    [InlineData("https://other.test/start", "other.test, which is outside example.test")]
    [InlineData("https://badexample.test/start", "badexample.test, which is outside example.test")]
    public async Task A_link_that_is_handed_out_off_the_domain_fails_without_a_request(string target, string reason)
    {
        // Arrange
        using var f = new EndpointsFixture();
        var site = new EndpointLinkSite();
        f.Transport = site.Open;

        // Act
        var result = await f.Run("links", EndpointDeclarations.Links($"    - url: {target}\n      label: tile"));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain($"FAIL tile {target}: points at ", StringComparison.Ordinal);
        result.Output.ShouldContain(reason, StringComparison.Ordinal);
        site.Requests.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("https://192.168.178.34/login", "the raw IP 192.168.178.34")]
    [InlineData("https://192.168.001.34/login", "the raw IP 192.168.1.34")]
    [InlineData("https://elsewhere.test/login", "elsewhere.test, which is outside example.test")]
    [InlineData("//10.0.0.9/login", "10.0.0.9")]
    public async Task A_redirect_hop_off_the_domain_or_onto_an_address_fails_and_is_never_requested(string location, string reason)
    {
        // Arrange
        using var f = new EndpointsFixture();
        var site = new EndpointLinkSite();
        site.Redirect("https://app.example.test/start", 302, location);
        f.Transport = site.Open;

        // Act
        var result = await f.Run("links", EndpointDeclarations.Links(One));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("redirects to ", StringComparison.Ordinal);
        result.Output.ShouldContain(reason, StringComparison.Ordinal);
        site.Requests.ShouldHaveSingleItem().ShouldBe("GET https://app.example.test/start");
    }

    [Fact]
    public async Task A_see_other_redirect_is_inspected_too_and_a_redirect_without_a_usable_location_fails()
    {
        // Arrange
        using var f = new EndpointsFixture();
        var site = new EndpointLinkSite();
        site.Redirect("https://app.example.test/see-other", 303, "https://203.0.113.5/");
        site.Redirect("https://app.example.test/bare", 302, null);
        site.Redirect("https://app.example.test/mail", 302, "mailto:ops@example.test");
        f.Transport = site.Open;

        // Act
        var result = await f.Run("links", EndpointDeclarations.Links("    - url: https://app.example.test/see-other\n    - url: https://app.example.test/bare\n    - url: https://app.example.test/mail"));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("redirects to the raw IP 203.0.113.5", StringComparison.Ordinal);
        result.Output.ShouldContain("/bare: HTTP 302 without an http or https Location after 1 request(s)", StringComparison.Ordinal);
        result.Output.ShouldContain("/mail: HTTP 302 without an http or https Location", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_redirect_loop_stops_after_the_declared_number_of_hops()
    {
        // Arrange
        using var f = new EndpointsFixture();
        var site = new EndpointLinkSite();
        site.Redirect("https://app.example.test/start", 302, "/start");
        f.Transport = site.Open;

        // Act
        var result = await f.Run("links", EndpointDeclarations.Links(One, "\n  maxHops: 3"));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("more than 3 redirects, last hop https://app.example.test/start", StringComparison.Ordinal);
        site.Requests.Count.ShouldBe(3);
        var many = await f.Run("links", EndpointDeclarations.Links(One));
        many.ShouldNotLeakSecrets();
        many.Output.ShouldContain("more than 12 redirects", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_link_that_does_not_answer_is_unreachable_not_healthy_and_the_other_links_still_run()
    {
        // Arrange
        using var f = new EndpointsFixture();
        var site = new EndpointLinkSite();
        site.Answer("https://up.example.test/", 200, "ok");
        f.Transport = site.Open;

        // Act
        var result = await f.Run("links", EndpointDeclarations.Links("    - url: https://down.example.test/\n    - url: https://up.example.test/"));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("down.example.test/: unreachable: no answer within the deadline, or the connection failed", StringComparison.Ordinal);
        result.Output.ShouldContain("OK https://up.example.test/: no hop off example.test", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Each_declared_expectation_fails_by_name_and_passes_once_the_site_is_repaired()
    {
        // Arrange
        using var f = new EndpointsFixture();
        var site = new EndpointLinkSite();
        site.Answer("https://app.example.test/status", 502, "Bad Gateway");
        site.Redirect("https://app.example.test/target", 302, "https://app.example.test/wrong");
        site.Answer("https://app.example.test/marker", 200, "Ingress error page");
        f.Transport = site.Open;
        var declaration = EndpointDeclarations.Links("""
                - url: https://app.example.test/status
                  status: 200
                - url: https://app.example.test/target
                  redirectTo: https://app.example.test/login
                - url: https://app.example.test/marker
                  marker: Welcome
            """);

        // Act
        var result = await f.Run("links", declaration);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("/status: answered HTTP 502, declared 200", StringComparison.Ordinal);
        result.Output.ShouldContain("/target: redirects to 'https://app.example.test/wrong', declared 'https://app.example.test/login'", StringComparison.Ordinal);
        result.Output.ShouldContain("/marker: the body does not contain the declared marker 'Welcome'; an ingress error page is not the service", StringComparison.Ordinal);
        site.Answer("https://app.example.test/status", 200, "fine");
        site.Redirect("https://app.example.test/target", 302, "/login");
        site.Answer("https://app.example.test/login", 200, "login");
        site.Answer("https://app.example.test/marker", 200, "Welcome home");
        var links = await f.Run("links", declaration);
        links.ShouldNotLeakSecrets();
        links.ExitCode.ShouldBe(0);
    }

    [Fact]
    public async Task A_declared_redirect_that_does_not_happen_fails_and_a_link_listed_twice_is_requested_once()
    {
        // Arrange
        using var f = new EndpointsFixture();
        var site = new EndpointLinkSite();
        site.Answer("https://app.example.test/start", 200, "no redirect");
        f.Transport = site.Open;

        // Act
        var failing = await f.Run("links", EndpointDeclarations.Links("    - url: https://app.example.test/start\n      redirectTo: https://app.example.test/login"));

        // Assert
        failing.ShouldNotLeakSecrets();
        failing.Output.ShouldContain("redirects to 'nothing'", StringComparison.Ordinal);
        site.Requests.Clear();
        var result = await f.Run("links", EndpointDeclarations.Links("    - url: https://app.example.test/start\n      label: first\n    - url: https://app.example.test/start/\n      label: second"));
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(0);
        site.Requests.ShouldHaveSingleItem();
        result.Output.ShouldNotContain("second", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Real_sockets_see_only_the_declared_requests_and_a_declared_bundle_changes_nothing_for_plain_HTTP()
    {
        // Arrange
        using var server = new RecordingHttpServer();
        using var f = new EndpointsFixture();
        using var pki = new EndpointPki("Lab CA", f.Now);
        f.Write("pki/ca.pem", pki.AuthorityPem);
        var declaration = $"version: 1\nlinks:\n  domain: localhost\n  trust: pki/ca.pem\n  items:\n    - url: http://localhost:{server.Port}/start\n      status: 302\n";
        var result = await f.Run("links", declaration);
        result.ShouldNotLeakSecrets();

        // Act
        var seen = await server.Stop();

        // Assert
        result.ExitCode.ShouldBe(0, result.Output);
        seen.ShouldBe(["GET /start cookies=0", "GET /home cookies=0"]);
    }
}
