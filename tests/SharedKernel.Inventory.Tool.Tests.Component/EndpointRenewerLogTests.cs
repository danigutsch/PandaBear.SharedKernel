namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves that a renewer that crash-loops is told apart from one that decides, using the declared log of the renewer.</summary>
public sealed class EndpointRenewerLogTests
{
    private const string Renewer = EndpointRenewerHarness.Renewer;

    [Theory]
    [InlineData("time=1 msg=\"server responded with a certificate\"\n", "renewal loop alive: time=1 msg=\"server responded with a certificate\"")]
    [InlineData("acme: certificate expires in 80 days: no renewal.\n", "renewal loop alive: acme: certificate expires in 80 days: no renewal.")]
    [InlineData("/bin/sh: lego: not found\nacme: renewal is not needed\n", "renewal loop alive: acme: renewal is not needed")]
    public async Task A_log_that_ends_in_a_decision_passes(string log, string expected)
    {
        // Act
        var result = await EndpointRenewerHarness.Run(log);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(0, result.Output);
        result.Output.ShouldContain(expected, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("", "the renewer log is EMPTY: the renewal loop has produced nothing, so it has never renewed")]
    [InlineData("\n  \n", "the renewer log is EMPTY")]
    [InlineData("/bin/sh: lego: not found\n/bin/sh: lego: not found\n", "the renewal loop is failing, not renewing: '/bin/sh: lego: not found'")]
    [InlineData("renewal is not needed\n/bin/sh: lego: not found\n", "the renewal loop is failing, not renewing")]
    [InlineData("starting\nsleeping\n", "no renewer decision in the last 200 log lines: nothing proves renewal ever runs; last line 'sleeping'")]
    public async Task A_log_without_a_current_decision_fails_by_name(string log, string expected)
    {
        // Act
        var result = await EndpointRenewerHarness.Run(log);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain(expected, StringComparison.Ordinal);
        result.Output.ShouldContain("the certificate covers", StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_error_that_the_loop_has_since_recovered_from_is_not_a_failure()
    {
        // Act
        var result = await EndpointRenewerHarness.Run("/bin/sh: lego: not found\nserver responded with a certificate\n");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(0, result.Output);
    }

    [Fact]
    public async Task Declared_fragments_decide_and_only_the_last_200_lines_are_judged()
    {
        // Arrange
        using var f = new EndpointsFixture();
        using var pki = new EndpointPki("Lab CA", f.Now);
        using var server = new TlsEndpoint(pki.Issue(f.Now.AddDays(-1), f.Now.AddDays(80), "app.example.test"));
        f.Write("pki/ca.pem", pki.AuthorityPem);
        f.Write("logs/renewer.log", "cycle complete\n" + string.Concat(Enumerable.Repeat("idle\n", 200)));
        var declaration = EndpointDeclarations.Certificate(server.Port, extra: EndpointRenewerHarness.RenewerFile + "\n        decisions: [cycle complete]\n        errors: [boom]");

        // Act
        var result = await f.Run("certificates", declaration);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("no renewer decision in the last 200 log lines", StringComparison.Ordinal);
        f.Write("logs/renewer.log", "cycle complete\n");
        var certificates = await f.Run("certificates", declaration);
        certificates.ShouldNotLeakSecrets();
        certificates.ExitCode.ShouldBe(0);
    }

    [Fact]
    public async Task A_log_that_cannot_be_read_leaves_the_renewer_unproven()
    {
        // Arrange
        using var f = new EndpointsFixture();
        using var pki = new EndpointPki("Lab CA", f.Now);
        using var server = new TlsEndpoint(pki.Issue(f.Now.AddDays(-1), f.Now.AddDays(80), "app.example.test"));
        f.Write("pki/ca.pem", pki.AuthorityPem);

        // Act
        var result = await f.Run("certificates", EndpointDeclarations.Certificate(server.Port, extra: Renewer));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain("the renewer log logs/renewer.log could not be read", StringComparison.Ordinal);
        result.Output.ShouldContain("the renewal loop is unproven", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("")]
    [InlineData("\n        decisions: [done]")]
    [InlineData("\n        errors: [boom]")]
    [InlineData("\n        decisions: []\n        errors: [boom]")]
    [InlineData("\n        decisions: [done]\n        errors: []")]
    public async Task A_renewer_log_without_its_decision_and_error_fragments_is_refused_before_any_connection(string fragments)
    {
        // Arrange
        using var f = new EndpointsFixture();

        // Act
        var result = await f.Run("certificates", EndpointDeclarations.Certificate(1, extra: EndpointRenewerHarness.RenewerFile + fragments));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(2);
    }
}
