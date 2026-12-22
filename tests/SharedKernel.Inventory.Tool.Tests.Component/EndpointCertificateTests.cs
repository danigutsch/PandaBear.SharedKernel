namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves the certificate checks against real TLS sockets: a healthy endpoint passes, and each fault fails by name and passes after repair.</summary>
public sealed class EndpointCertificateTests
{
    private const string Name = "app.example.test";

    [Fact]
    public async Task A_healthy_endpoint_passes_every_check_and_sends_no_application_data()
    {
        // Arrange
        using var f = new EndpointsFixture();
        using var pki = new EndpointPki("Lab CA", f.Now);
        using var server = new TlsEndpoint(pki.Issue(f.Now.AddDays(-1), f.Now.AddDays(40).AddHours(12), Name));
        f.Write("pki/ca.pem", pki.AuthorityPem);

        // Act
        var result = await f.Run("certificates", EndpointDeclarations.Certificate(server.Port));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(0, result.Output);
        result.Output.ShouldContain($"OK 127.0.0.1:{server.Port} ({Name}): certificate issued {f.Now.AddDays(-1):yyyy-MM-dd}, expires {f.Now.AddDays(40).AddHours(12):yyyy-MM-dd} (40 days left)", StringComparison.Ordinal);
        result.Output.ShouldContain($"({Name}): the certificate covers {Name}", StringComparison.Ordinal);
        result.Output.ShouldContain("the chain is trusted by the declared CA bundle, issued by 'CN=Lab CA'", StringComparison.Ordinal);
        server.Received.ShouldBe(0);
        f.Transports.ShouldBe(0);
    }

    [Fact]
    public async Task A_certificate_inside_the_warning_window_passes_with_a_warning()
    {
        // Arrange
        using var f = new EndpointsFixture();
        using var pki = new EndpointPki("Lab CA", f.Now);
        using var server = new TlsEndpoint(pki.Issue(f.Now.AddDays(-1), f.Now.AddDays(30).AddHours(12), Name));
        f.Write("pki/ca.pem", pki.AuthorityPem);

        // Act
        var result = await f.Run("certificates", EndpointDeclarations.Certificate(server.Port, "minDays: 21\n  warnDays: 45"));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(0, result.Output);
        result.Output.ShouldContain("OK WARNING 127.0.0.1", StringComparison.Ordinal);
        result.Output.ShouldContain("is inside the warning window of 45 days", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_certificate_past_the_fail_threshold_fails_by_name_and_the_renewed_one_passes()
    {
        // Arrange
        using var f = new EndpointsFixture();
        using var pki = new EndpointPki("Lab CA", f.Now);
        using var server = new TlsEndpoint(pki.Issue(f.Now.AddDays(-80), f.Now.AddDays(10).AddHours(12), Name));
        f.Write("pki/ca.pem", pki.AuthorityPem);

        // Act
        var result = await f.Run("certificates", EndpointDeclarations.Certificate(server.Port));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("FAIL 127.0.0.1", StringComparison.Ordinal);
        result.Output.ShouldContain("certificate expires in 10 days (< 21)", StringComparison.Ordinal);
        result.Output.ShouldContain("the renewer is not keeping up", StringComparison.Ordinal);
        result.Output.ShouldContain("OK 127.0.0.1", StringComparison.Ordinal);
        result.Output.ShouldContain("the certificate covers", StringComparison.Ordinal);
        server.Certificate = pki.Issue(f.Now.AddDays(-1), f.Now.AddDays(80), Name);
        var certificatesRun = await f.Run("certificates", EndpointDeclarations.Certificate(server.Port));
        certificatesRun.ShouldNotLeakSecrets();
        certificatesRun.ExitCode.ShouldBe(0);
    }

    [Fact]
    public async Task An_expired_certificate_fails_with_negative_days_left()
    {
        // Arrange
        using var f = new EndpointsFixture();
        using var pki = new EndpointPki("Lab CA", f.Now);
        using var server = new TlsEndpoint(pki.Issue(f.Now.AddDays(-90), f.Now.AddDays(-1).AddHours(-12), Name));
        f.Write("pki/ca.pem", pki.AuthorityPem);

        // Act
        var result = await f.Run("certificates", EndpointDeclarations.Certificate(server.Port));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("certificate expires in -2 days (< 21)", StringComparison.Ordinal);
        result.Output.ShouldContain("the chain is trusted by the declared CA bundle", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_certificate_for_another_name_fails_only_the_name_check_and_the_right_one_passes()
    {
        // Arrange
        using var f = new EndpointsFixture();
        using var pki = new EndpointPki("Lab CA", f.Now);
        using var server = new TlsEndpoint(pki.Issue(f.Now.AddDays(-1), f.Now.AddDays(80), "other.example.test"));
        f.Write("pki/ca.pem", pki.AuthorityPem);

        // Act
        var result = await f.Run("certificates", EndpointDeclarations.Certificate(server.Port));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain($"the certificate does not cover the name {Name}; it covers other.example.test", StringComparison.Ordinal);
        result.Output.ShouldContain("the chain is trusted by the declared CA bundle", StringComparison.Ordinal);
        result.Output.ShouldNotContain("expires in", StringComparison.Ordinal);
        server.Certificate = pki.Issue(f.Now.AddDays(-1), f.Now.AddDays(80), Name);
        var certificatesRun = await f.Run("certificates", EndpointDeclarations.Certificate(server.Port));
        certificatesRun.ShouldNotLeakSecrets();
        certificatesRun.ExitCode.ShouldBe(0);
    }

    [Fact]
    public async Task A_certificate_with_no_alternative_names_fails_the_name_check_and_says_so()
    {
        // Arrange
        using var f = new EndpointsFixture();
        using var pki = new EndpointPki("Lab CA", f.Now);
        using var server = new TlsEndpoint(pki.IssueWithoutNames(f.Now.AddDays(-1), f.Now.AddDays(80), "other.example.test"));
        f.Write("pki/ca.pem", pki.AuthorityPem);

        // Act
        var result = await f.Run("certificates", EndpointDeclarations.Certificate(server.Port));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain($"does not cover the name {Name}; it covers no subject alternative name", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_chain_from_an_undeclared_issuer_fails_only_the_chain_check_and_the_declared_issuer_passes()
    {
        // Arrange
        using var f = new EndpointsFixture();
        using var declared = new EndpointPki("Lab CA", f.Now);
        using var rogue = new EndpointPki("Rogue CA", f.Now);
        using var server = new TlsEndpoint(rogue.Issue(f.Now.AddDays(-1), f.Now.AddDays(80), Name));
        f.Write("pki/ca.pem", declared.AuthorityPem);

        // Act
        var result = await f.Run("certificates", EndpointDeclarations.Certificate(server.Port));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("the chain is not trusted by the declared CA bundle (", StringComparison.Ordinal);
        result.Output.ShouldContain("issuer 'CN=Rogue CA'", StringComparison.Ordinal);
        result.Output.ShouldContain($"the certificate covers {Name}", StringComparison.Ordinal);
        server.Certificate = declared.Issue(f.Now.AddDays(-1), f.Now.AddDays(80), Name);
        var certificatesRun = await f.Run("certificates", EndpointDeclarations.Certificate(server.Port));
        certificatesRun.ShouldNotLeakSecrets();
        certificatesRun.ExitCode.ShouldBe(0);
    }

    [Fact]
    public async Task Without_a_declared_bundle_a_private_issuer_is_not_trusted_by_the_system_store()
    {
        // Arrange
        using var f = new EndpointsFixture();
        using var pki = new EndpointPki("Lab CA", f.Now);
        using var server = new TlsEndpoint(pki.Issue(f.Now.AddDays(-1), f.Now.AddDays(80), Name));

        // Act
        var result = await f.Run("certificates", EndpointDeclarations.Certificate(server.Port, trust: string.Empty));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("the chain is not trusted by the system store", StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_endpoint_that_refuses_connections_is_unreachable_and_never_a_pass()
    {
        // Arrange
        using var f = new EndpointsFixture();
        using var sockets = new EndpointSockets();

        // Act
        var result = await f.Run("certificates", EndpointDeclarations.Certificate(sockets.Closed(), trust: string.Empty));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain("unreachable, no TLS handshake: SocketException", StringComparison.Ordinal);
        result.Output.ShouldContain("the certificate is unproven", StringComparison.Ordinal);
        result.Output.ShouldNotContain("OK", StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_endpoint_that_never_completes_the_handshake_fails_within_the_deadline()
    {
        // Arrange
        using var f = new EndpointsFixture();
        using var sockets = new EndpointSockets();

        // Act
        var result = await f.Run("certificates", EndpointDeclarations.Certificate(sockets.Open(), trust: string.Empty), "0.5");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain("no TLS handshake: no answer within the deadline", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_server_that_speaks_no_secure_protocol_fails_the_handshake_by_name()
    {
        // Arrange
        using var f = new EndpointsFixture();
        using var listener = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
        listener.Start();
        var port = ((System.Net.IPEndPoint)listener.LocalEndpoint).Port;
        var serving = Task.Run(async () =>
        {
            using var client = await listener.AcceptTcpClientAsync(TestContext.Current.CancellationToken);
            await client.GetStream().WriteAsync("HTTP/1.1 400 Bad Request\r\n\r\n"u8.ToArray(), TestContext.Current.CancellationToken);
        }, TestContext.Current.CancellationToken);
        var result = await f.Run("certificates", EndpointDeclarations.Certificate(port, trust: string.Empty));
        result.ShouldNotLeakSecrets();

        // Act
        await serving;

        // Assert
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain("no TLS handshake", StringComparison.Ordinal);
    }
}
