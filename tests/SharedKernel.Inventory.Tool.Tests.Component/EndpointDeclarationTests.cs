namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves that a declaration is validated completely before any file is read or any probe is sent, and that nothing unproven reads as healthy.</summary>
public sealed class EndpointDeclarationTests
{
    private static readonly string[] Kinds = ["certificates", "listeners", "links"];

    [Theory]
    [InlineData("version: 1\n")]
    [InlineData("version: 1\ncertificates:\n  endpoints:\n    - host: a.test\n      port: 443\n")]
    [InlineData("version: 2\ncertificates:\n  minDays: 21\n  endpoints:\n    - host: a.test\n      port: 443\n")]
    [InlineData("version: 1\nsurprise: true\ncertificates:\n  minDays: 21\n  endpoints:\n    - host: a.test\n      port: 443\n")]
    [InlineData("version: 1\ncertificates:\n  minDays: 21\n  endpoints: []\n")]
    [InlineData("version: 1\ncertificates:\n  minDays: 30\n  warnDays: 10\n  endpoints:\n    - host: a.test\n      port: 443\n")]
    [InlineData("version: 1\ncertificates:\n  minDays: 21\n  endpoints:\n    - host: a.test\n      port: 0\n")]
    [InlineData("version: 1\ncertificates:\n  minDays: 21\n  endpoints:\n    - host: a.test\n      port: 65536\n")]
    [InlineData("version: 1\ncertificates:\n  minDays: 21\n  endpoints:\n    - host: 'a b'\n      port: 443\n")]
    [InlineData("version: 1\ncertificates:\n  minDays: 21\n  endpoints:\n    - host: a.test\n      port: 443\n    - host: A.test\n      port: 443\n")]
    [InlineData("version: 1\ncertificates:\n  minDays: 21\n  trust: /etc/ssl/ca.pem\n  endpoints:\n    - host: a.test\n      port: 443\n")]
    [InlineData("version: 1\ncertificates:\n  minDays: 21\n  trust: ../ca.pem\n  endpoints:\n    - host: a.test\n      port: 443\n")]
    [InlineData("version: 1\nlisteners:\n  address: 127.0.0.1\n")]
    [InlineData("version: 1\nlisteners:\n  address: 127.0.0.1\n  open: [80]\n  closed: [80]\n")]
    [InlineData("version: 1\nlisteners:\n  address: 127.0.0.1\n  open: [80, 80]\n")]
    [InlineData("version: 1\nlisteners:\n  address: 127.0.0.1\n  census:\n    file: ss.txt\n    format: lsof\n")]
    [InlineData("version: 1\nlisteners:\n  address: 127.0.0.1\n  census:\n    file: ss.txt\n    format: ss\n    expected:\n      - port: abc\n        reason: because\n")]
    [InlineData("version: 1\nlisteners:\n  address: 127.0.0.1\n  census:\n    file: ss.txt\n    format: ss\n    expected:\n      - port: 9000-8000\n        reason: backwards\n")]
    [InlineData("version: 1\nlisteners:\n  address: 127.0.0.1\n  census:\n    file: ss.txt\n    format: ss\n    expected:\n      - port: 22\n        reason: ''\n")]
    [InlineData("version: 1\nlisteners:\n  address: 127.0.0.1\n  census:\n    file: ss.txt\n    format: ss\n    declared: [not-an-address]\n")]
    [InlineData("version: 1\nlisteners:\n  address: 127.0.0.1\n  census:\n    file: ss.txt\n    format: ss\n    edgeAttested: yesterday\n")]
    [InlineData("version: 1\nlisteners:\n  address: 127.0.0.1\n  census:\n    file: ss.txt\n    format: ss\n    tailnet: [nope]\n")]
    [InlineData("version: 1\nlinks:\n  domain: example.test\n  items: []\n")]
    [InlineData("version: 1\nlinks:\n  domain: example.test\n  maxHops: 0\n  items:\n    - url: https://a.example.test/\n")]
    [InlineData("version: 1\nlinks:\n  domain: example.test\n  items:\n    - url: ftp://a.example.test/\n")]
    [InlineData("version: 1\nlinks:\n  domain: example.test\n  items:\n    - url: https://user:pw@a.example.test/\n")]
    [InlineData("version: 1\nlinks:\n  domain: example.test\n  items:\n    - url: https://a.example.test/\n      status: 42\n")]
    public async Task An_invalid_declaration_fails_before_any_probe_for_every_command(string declaration)
    {
        // Act
        foreach (var kind in Kinds)
        {
            var (result, transports) = await EndpointInvalidRun.Run(kind, declaration);
            result.ShouldNotLeakSecrets();
            result.ExitCode.ShouldBe(2, kind + ": " + result.Output);
            result.Output.ShouldContain("Invalid endpoints declaration", StringComparison.Ordinal);
            transports.ShouldBe(0);
        }
    }

    [Theory]
    [InlineData("certificates")]
    [InlineData("listeners")]
    [InlineData("links")]
    public async Task A_command_whose_section_is_not_declared_proves_nothing_and_fails(string kind)
    {
        // Arrange
        using var f = new EndpointsFixture();
        var others = Kinds.First(name => name != kind);
        var declaration = others switch
        {
            "certificates" => EndpointDeclarations.Certificate(1),
            "listeners" => EndpointDeclarations.Ports([1], []),
            _ => EndpointDeclarations.Links("    - url: https://a.example.test/")
        };

        // Act
        var result = await f.Run(kind, declaration);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain($"The declaration has no {kind} section, so nothing is proven.", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_missing_declaration_and_an_unusable_timeout_fail_without_a_probe()
    {
        // Arrange
        using var f = new EndpointsFixture();

        // Act, Assert
        var links = await f.Run("links", string.Empty, missing: true);
        links.ShouldNotLeakSecrets();
        links.ExitCode.ShouldBe(2);
        var result = await f.Run("links", EndpointDeclarations.Links("    - url: https://a.example.test/"), "NaN");
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain("Supply a finite per-request timeout", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_trust_bundle_that_is_missing_or_holds_no_certificate_fails_before_any_connection()
    {
        // Arrange
        using var f = new EndpointsFixture();
        using var pki = new EndpointPki("Lab CA", f.Now);
        using var server = new TlsEndpoint(pki.Issue(f.Now.AddDays(-1), f.Now.AddDays(80), "app.example.test"));

        // Act
        var missing = await f.Run("certificates", EndpointDeclarations.Certificate(server.Port));

        // Assert
        missing.ShouldNotLeakSecrets();
        missing.ExitCode.ShouldBe(2);
        missing.Output.ShouldContain("Invalid endpoints declaration input", StringComparison.Ordinal);
        f.Write("pki/ca.pem", "this is not a certificate");
        var notPem = await f.Run("certificates", EndpointDeclarations.Certificate(server.Port));
        notPem.ShouldNotLeakSecrets();
        notPem.ExitCode.ShouldBe(2);
        notPem.Output.ShouldContain("The declared CA bundle holds no certificate.", StringComparison.Ordinal);
        server.Handshakes.ShouldBe(0);
    }
}
