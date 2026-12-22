using System.Globalization;
using System.Security.Cryptography.X509Certificates;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Pins the exact verdicts, the validity boundaries and the certificate fields of the PostgreSQL TLS identity.</summary>
public sealed class PostgresTlsVerdictTests
{
    private const string Ten = "version: 1\nsubject: pg-primary\nnames: [192.0.2.34, db.example.test]\ndays: 10\n";

    [Fact]
    public async Task The_validity_verdict_names_the_first_and_last_day()
    {
        // Arrange
        using var f = new PostgresTlsFixture();

        var minted = await f.Mint("out", Ten);
        minted.ShouldNotLeakSecrets();

        var first = f.Now.UtcDateTime.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        // Act
        var last = f.Now.UtcDateTime.AddDays(10).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        // Assert
        minted.ExitCode.ShouldBe(0, minted.Output);
        minted.Output.ShouldContain($"OK the certificate is inside its validity window (valid {first} to {last})\n", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_certificate_is_valid_at_its_first_and_last_second_and_not_a_second_outside()
    {
        // Arrange
        using var f = new PostgresTlsFixture();

        // Act, Assert
        var minted = await f.Mint("out", Ten);
        minted.ShouldNotLeakSecrets();
        minted.ExitCode.ShouldBe(0);

        var atStart = await f.Verify("out", Ten, f.Now);
        atStart.ShouldNotLeakSecrets();
        var atEnd = await f.Verify("out", Ten, f.Now.AddDays(10));
        atEnd.ShouldNotLeakSecrets();
        var before = await f.Verify("out", Ten, f.Now.AddSeconds(-1));
        before.ShouldNotLeakSecrets();
        var after = await f.Verify("out", Ten, f.Now.AddDays(10).AddSeconds(1));
        after.ShouldNotLeakSecrets();

        atStart.ExitCode.ShouldBe(0, atStart.Output);
        atEnd.ExitCode.ShouldBe(0, atEnd.Output);
        before.ExitCode.ShouldBe(1);
        before.Output.ShouldContain("FAIL the certificate is not valid yet (valid ", StringComparison.Ordinal);
        after.ExitCode.ShouldBe(1);
        after.Output.ShouldContain("FAIL the certificate has expired (valid ", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_certificate_that_is_not_a_pem_is_the_only_finding_and_nothing_else_is_claimed()
    {
        // Arrange
        using var f = new PostgresTlsFixture();

        // Act, Assert
        var minted = await f.Mint("out", Ten);
        minted.ShouldNotLeakSecrets();
        minted.ExitCode.ShouldBe(0);
        f.Replace("out/server.crt", "not a certificate");

        var result = await f.Verify("out", Ten);
        result.ShouldNotLeakSecrets();

        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("FAIL server.crt is not a PEM certificate\n", StringComparison.Ordinal);
        result.Output.ShouldNotContain("TLS pair", StringComparison.Ordinal);
        result.Output.ShouldNotContain("validity window", StringComparison.Ordinal);
        result.Output.ShouldNotContain("covers", StringComparison.Ordinal);
        result.Output.ShouldNotContain("pinned", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_pair_that_does_not_match_claims_nothing_about_dates_names_or_pinning()
    {
        // Arrange
        using var f = new PostgresTlsFixture();

        // Act, Assert
        var firstMint = await f.Mint("one", Ten);
        firstMint.ShouldNotLeakSecrets();
        firstMint.ExitCode.ShouldBe(0);
        var secondMint = await f.Mint("two", Ten);
        secondMint.ShouldNotLeakSecrets();
        secondMint.ExitCode.ShouldBe(0);
        f.Copy("server.crt", "two", "one");

        var result = await f.Verify("one", Ten);
        result.ShouldNotLeakSecrets();

        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("FAIL TLS pair mismatch: the certificate's public key is not the private key's;", StringComparison.Ordinal);
        result.Output.ShouldNotContain("validity window", StringComparison.Ordinal);
        result.Output.ShouldNotContain("covers", StringComparison.Ordinal);
        result.Output.ShouldNotContain("pinned", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Minting_over_both_halves_refuses_with_the_full_instruction_and_prints_nothing_else()
    {
        // Arrange
        using var f = new PostgresTlsFixture();

        // Act, Assert
        var minted = await f.Mint("out", Ten);
        minted.ShouldNotLeakSecrets();
        minted.ExitCode.ShouldBe(0);

        var refused = await f.Mint("out", Ten);
        refused.ShouldNotLeakSecrets();

        refused.ExitCode.ShouldBe(2);
        refused.Output.ShouldBe("Refusing to mint: server.crt and server.key already exist; mint --rotate replaces BOTH halves, and every standby that pins the old certificate must then be re-seeded.\n");
    }

    [Fact]
    public async Task The_minted_certificate_is_a_critical_leaf_with_a_key_identifier_and_a_wide_positive_serial()
    {
        // Arrange
        using var f = new PostgresTlsFixture();

        // Act, Assert
        var minted = await f.Mint("out", Ten);
        minted.ShouldNotLeakSecrets();
        minted.ExitCode.ShouldBe(0);

        using var certificate = f.Certificate("out/server.crt");

        var constraints = certificate.Extensions.OfType<X509BasicConstraintsExtension>().ShouldHaveSingleItem();
        constraints.Critical.ShouldBeTrue();
        constraints.CertificateAuthority.ShouldBeFalse();
        constraints.HasPathLengthConstraint.ShouldBeFalse();
        var identifier = certificate.Extensions.OfType<X509SubjectKeyIdentifierExtension>().ShouldHaveSingleItem();
        identifier.Critical.ShouldBeFalse();
        identifier.SubjectKeyIdentifier.ShouldBe(new X509SubjectKeyIdentifierExtension(certificate.PublicKey, false).SubjectKeyIdentifier);
        var serial = certificate.SerialNumberBytes.ToArray();
        serial.Length.ShouldBe(16);
        var topBits = serial[0] & 0xC0;
        topBits.ShouldBe(0x40);
    }
}
