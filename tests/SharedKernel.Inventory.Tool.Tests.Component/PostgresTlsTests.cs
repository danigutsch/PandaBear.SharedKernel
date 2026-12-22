using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves minting and verifying the TLS identity of a PostgreSQL pair: one key and one self-signed certificate, written owner-only, refused to be replaced by accident, and judged by the checks that a standby's verify-full relies on.</summary>
public sealed class PostgresTlsTests
{
    private const string Ten = "version: 1\nsubject: pg-primary\nnames: [192.0.2.34]\ndays: 10\n";

    [Fact]
    public async Task Minting_writes_one_consistent_identity_that_verifies_and_prints_no_key()
    {
        // Arrange
        using var f = new PostgresTlsFixture();

        // Act
        var minted = await f.Mint("out");

        // Assert
        minted.ShouldNotLeakSecrets();
        minted.ExitCode.ShouldBe(0, minted.Output);
        minted.Output.ShouldContain("OK wrote server.crt (public) and server.key (private, owner-only)", StringComparison.Ordinal);
        minted.Output.ShouldContain("OK TLS pair consistent", StringComparison.Ordinal);
        minted.Output.ShouldContain("OK the certificate covers 192.0.2.34, db.example.test", StringComparison.Ordinal);
        minted.Output.ShouldContain("self-signed and can be pinned, SHA-256 ", StringComparison.Ordinal);
        f.Snapshot("out").Keys.Order().ToArray().ShouldBe(["server.crt", "server.key"]);
        f.Text("out/server.key").StartsWith("-----BEGIN PRIVATE KEY-----", StringComparison.Ordinal).ShouldBeTrue();
        f.Text("out/server.crt").StartsWith("-----BEGIN CERTIFICATE-----", StringComparison.Ordinal).ShouldBeTrue();
        var again = await f.Verify("out");
        again.ShouldNotLeakSecrets();
        again.ExitCode.ShouldBe(0, again.Output);
        again.Output.ShouldContain(OperatingSystem.IsWindows() ? "OK server.key permissions are not checked on this platform" : "OK server.key is readable by its owner only", StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_minted_certificate_has_the_declared_subject_names_validity_and_a_fresh_serial()
    {
        // Arrange
        using var f = new PostgresTlsFixture();

        // Act, Assert
        var mintedA = await f.Mint("a", "version: 1\nsubject: pg-primary\nnames: [192.0.2.34, db.example.test, '2001:db8::34']\ndays: 30\n");
        mintedA.ShouldNotLeakSecrets();
        mintedA.ExitCode.ShouldBe(0);
        var mintedB = await f.Mint("b");
        mintedB.ShouldNotLeakSecrets();
        mintedB.ExitCode.ShouldBe(0);
        using var certificate = f.Certificate("a/server.crt");
        certificate.Subject.ShouldBe("CN=pg-primary");
        certificate.Issuer.ShouldBe(certificate.Subject);
        certificate.NotBefore.ToUniversalTime().ShouldBe(f.Now.UtcDateTime);
        certificate.NotAfter.ToUniversalTime().ShouldBe(f.Now.UtcDateTime.AddDays(30));
        certificate.PublicKey.Oid.Value.ShouldBe("1.2.840.10045.2.1");
        using var key = certificate.GetECDsaPublicKey();
        key!.KeySize.ShouldBe(256);
        certificate.SignatureAlgorithm.Value.ShouldBe("1.2.840.10045.4.3.2");
        var constraints = certificate.Extensions.OfType<X509BasicConstraintsExtension>().ShouldHaveSingleItem();
        constraints.CertificateAuthority.ShouldBeFalse();
        var raw = certificate.Extensions.First(static e => e.Oid?.Value == "2.5.29.17").RawData;
        var alternative = new X509SubjectAlternativeNameExtension(raw, false);
        alternative.EnumerateDnsNames().ToArray().ShouldBe(["db.example.test"]);
        alternative.EnumerateIPAddresses().Select(static a => a.ToString()).ToArray().ShouldBe(["192.0.2.34", "2001:db8::34"]);
        using var other = f.Certificate("b/server.crt");
        other.SerialNumber.ShouldNotBe(certificate.SerialNumber);
        other.NotAfter.ToUniversalTime().ShouldBe(f.Now.UtcDateTime.AddDays(3650));
    }

    [UnixFact]
    [UnsupportedOSPlatform("windows")]
    public async Task The_key_file_is_owner_only_and_no_temporary_file_is_left()
    {
        // Arrange
        using var f = new PostgresTlsFixture();

        // Act, Assert
        var minted = await f.Mint("out");
        minted.ShouldNotLeakSecrets();
        minted.ExitCode.ShouldBe(0);
        f.Mode("out/server.key").ShouldBe(UnixFileMode.UserRead | UnixFileMode.UserWrite);
        f.Mode("out").ShouldBe(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        f.Snapshot("out").Count.ShouldBe(2);
    }

    [Theory]
    [InlineData("server.key", "server.crt")]
    [InlineData("server.crt", "server.key")]
    public async Task Minting_again_refuses_to_replace_existing_material_and_leaves_it_untouched(string existing, string removed)
    {
        // Arrange
        using var f = new PostgresTlsFixture();

        // Act, Assert
        var minted = await f.Mint("out");
        minted.ShouldNotLeakSecrets();
        minted.ExitCode.ShouldBe(0);
        f.Delete($"out/{removed}");
        var before = f.Snapshot("out");
        var refused = await f.Mint("out");
        refused.ShouldNotLeakSecrets();
        refused.ExitCode.ShouldBe(2);
        refused.Output.ShouldContain($"Refusing to mint: {existing} already exist", StringComparison.Ordinal);
        refused.Output.ShouldContain("mint --rotate replaces BOTH halves, and every standby that pins the old certificate must then be re-seeded.", StringComparison.Ordinal);
        var after = f.Snapshot("out");
        after.Keys.Order().ToArray().ShouldBe([.. before.Keys.Order()]);
        after[existing].ShouldBe(before[existing]);
    }

    [Fact]
    public async Task Minting_again_names_both_existing_files()
    {
        // Arrange
        using var f = new PostgresTlsFixture();

        // Act, Assert
        var minted = await f.Mint("out");
        minted.ShouldNotLeakSecrets();
        minted.ExitCode.ShouldBe(0);

        var refused = await f.Mint("out");
        refused.ShouldNotLeakSecrets();

        refused.ExitCode.ShouldBe(2);
        refused.Output.ShouldContain("Refusing to mint: server.crt and server.key already exist", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Rotating_replaces_both_halves_with_a_new_consistent_identity()
    {
        // Arrange
        using var f = new PostgresTlsFixture();

        // Act, Assert
        var minted = await f.Mint("out");
        minted.ShouldNotLeakSecrets();
        minted.ExitCode.ShouldBe(0);
        var before = f.Snapshot("out");
        var rotated = await f.Mint("out", rotate: true);
        rotated.ShouldNotLeakSecrets();
        rotated.ExitCode.ShouldBe(0, rotated.Output);
        var after = f.Snapshot("out");
        after["server.key"].ShouldNotBe(before["server.key"]);
        after["server.crt"].ShouldNotBe(before["server.crt"]);
        var verified = await f.Verify("out");
        verified.ShouldNotLeakSecrets();
        verified.ExitCode.ShouldBe(0);
    }

    [UnixFact]
    [UnsupportedOSPlatform("windows")]
    public async Task A_rotated_key_is_owner_only_again_whatever_the_old_one_allowed()
    {
        // Arrange
        using var f = new PostgresTlsFixture();

        // Act, Assert
        var minted = await f.Mint("out");
        minted.ShouldNotLeakSecrets();
        minted.ExitCode.ShouldBe(0);
        f.SetMode("out/server.key", UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.OtherRead);
        var rotated = await f.Mint("out", rotate: true);
        rotated.ShouldNotLeakSecrets();
        rotated.ExitCode.ShouldBe(0);
        f.Mode("out/server.key").ShouldBe(UnixFileMode.UserRead | UnixFileMode.UserWrite);
    }

    [Fact]
    public async Task A_key_from_another_mint_is_a_mismatch()
    {
        // Arrange
        using var f = new PostgresTlsFixture();

        // Act, Assert
        var mintedA = await f.Mint("a");
        mintedA.ShouldNotLeakSecrets();
        mintedA.ExitCode.ShouldBe(0);
        var mintedB = await f.Mint("b");
        mintedB.ShouldNotLeakSecrets();
        mintedB.ExitCode.ShouldBe(0);
        f.Copy("server.key", "b", "a");
        var result = await f.Verify("a");
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("FAIL TLS pair mismatch: the certificate's public key is not the private key's", StringComparison.Ordinal);
        result.Output.ShouldNotContain("validity window", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_certificate_of_another_identity_does_not_match_this_key()
    {
        // Arrange
        using var f = new PostgresTlsFixture();

        // Act, Assert
        var mintedA = await f.Mint("a");
        mintedA.ShouldNotLeakSecrets();
        mintedA.ExitCode.ShouldBe(0);
        var mintedB = await f.Mint("b");
        mintedB.ShouldNotLeakSecrets();
        mintedB.ExitCode.ShouldBe(0);
        f.Copy("server.crt", "b", "a");
        var verified = await f.Verify("a");
        verified.ShouldNotLeakSecrets();
        verified.Output.ShouldContain("FAIL TLS pair mismatch", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("server.key")]
    [InlineData("server.crt")]
    public async Task A_missing_half_is_named_and_a_missing_pair_names_both(string missing)
    {
        // Arrange
        using var f = new PostgresTlsFixture();

        // Act, Assert
        var minted = await f.Mint("out");
        minted.ShouldNotLeakSecrets();
        minted.ExitCode.ShouldBe(0);
        f.Delete($"out/{missing}");
        var half = await f.Verify("out");
        half.ShouldNotLeakSecrets();
        half.ExitCode.ShouldBe(1);
        half.Output.ShouldContain($"FAIL half-entered TLS pair: {missing} missing or unreadable", StringComparison.Ordinal);
        f.Delete("out");
        var none = await f.Verify("out");
        none.ShouldNotLeakSecrets();
        none.ExitCode.ShouldBe(1);
        none.Output.ShouldContain("server.key missing", StringComparison.Ordinal);
        none.Output.ShouldContain("server.crt missing", StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_empty_half_is_a_half_entered_pair()
    {
        // Arrange
        using var f = new PostgresTlsFixture();

        // Act, Assert
        var minted = await f.Mint("out");
        minted.ShouldNotLeakSecrets();
        minted.ExitCode.ShouldBe(0);
        f.Empty("out/server.crt");
        var result = await f.Verify("out");
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("FAIL half-entered TLS pair: server.crt is empty", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("not a certificate", "server.crt", "is not a PEM certificate")]
    [InlineData("-----BEGIN PRIVATE KEY-----\nAAAA\n-----END PRIVATE KEY-----\n", "server.key", "is not an unencrypted EC or RSA private key")]
    [InlineData("garbage", "server.key", "is not an unencrypted EC or RSA private key")]
    public async Task Unparseable_halves_fail_without_echoing_their_content(string content, string file, string message)
    {
        // Arrange
        using var f = new PostgresTlsFixture();

        // Act, Assert
        var minted = await f.Mint("out");
        minted.ShouldNotLeakSecrets();
        minted.ExitCode.ShouldBe(0);
        f.Replace($"out/{file}", content);
        var result = await f.Verify("out");
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain(message, StringComparison.Ordinal);
        result.Output.ShouldNotContain("AAAA", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_certificate_with_a_damaged_signature_is_not_one_that_can_be_pinned()
    {
        // Arrange
        using var f = new PostgresTlsFixture();

        // Act, Assert
        var minted = await f.Mint("out");
        minted.ShouldNotLeakSecrets();
        minted.ExitCode.ShouldBe(0);
        f.Tamper("out/server.crt");
        var result = await f.Verify("out");
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("FAIL the certificate is not self-signed by its own key, or its signature is damaged", StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_expired_certificate_and_one_that_is_not_valid_yet_fail_by_name()
    {
        // Arrange
        using var f = new PostgresTlsFixture();

        // Act, Assert
        var minted = await f.Mint("out", Ten);
        minted.ShouldNotLeakSecrets();
        minted.ExitCode.ShouldBe(0);
        var late = await f.Verify("out", Ten, f.Now.AddDays(11));
        late.ShouldNotLeakSecrets();
        late.ExitCode.ShouldBe(1);
        late.Output.ShouldContain("FAIL the certificate has expired (valid ", StringComparison.Ordinal);
        var early = await f.Verify("out", Ten, f.Now.AddDays(-1));
        early.ShouldNotLeakSecrets();
        early.ExitCode.ShouldBe(1);
        early.Output.ShouldContain("FAIL the certificate is not valid yet (valid ", StringComparison.Ordinal);
        var current = await f.Verify("out", Ten, f.Now.AddDays(5));
        current.ShouldNotLeakSecrets();
        current.ExitCode.ShouldBe(0);
    }

    [Fact]
    public async Task A_name_that_the_certificate_does_not_cover_fails_and_names_what_is_missing()
    {
        // Arrange
        using var f = new PostgresTlsFixture();

        // Act, Assert
        var minted = await f.Mint("out");
        minted.ShouldNotLeakSecrets();
        minted.ExitCode.ShouldBe(0);
        var result = await f.Verify("out", "version: 1\nsubject: pg-primary\nnames: [192.0.2.34, 192.0.2.35, other.example.test]\ndays: 30\n");
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("FAIL the certificate does not cover 192.0.2.35, other.example.test; a client with sslmode=verify-full would refuse it", StringComparison.Ordinal);
        var differentCase = await f.Verify("out", "version: 1\nsubject: pg-primary\nnames: [DB.Example.Test]\ndays: 30\n");
        differentCase.ShouldNotLeakSecrets();
        differentCase.ExitCode.ShouldBe(0);
    }

    [UnixFact]
    [UnsupportedOSPlatform("windows")]
    public async Task A_key_that_other_users_can_read_fails_and_its_repair_passes()
    {
        // Arrange
        using var f = new PostgresTlsFixture();

        // Act, Assert
        var minted = await f.Mint("out");
        minted.ShouldNotLeakSecrets();
        minted.ExitCode.ShouldBe(0);
        f.SetMode("out/server.key", UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead);
        var result = await f.Verify("out");
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("FAIL server.key is accessible to its group or to others", StringComparison.Ordinal);
        f.SetMode("out/server.key", UnixFileMode.UserRead | UnixFileMode.UserWrite);
        var repaired = await f.Verify("out");
        repaired.ShouldNotLeakSecrets();
        repaired.ExitCode.ShouldBe(0);
    }

    [UnixFact]
    [UnsupportedOSPlatform("windows")]
    public async Task A_key_that_cannot_be_read_is_an_unreadable_half()
    {
        // Arrange
        using var f = new PostgresTlsFixture();

        // Act, Assert
        var minted = await f.Mint("out");
        minted.ShouldNotLeakSecrets();
        minted.ExitCode.ShouldBe(0);
        f.SetMode("out/server.key", UnixFileMode.None);
        if (f.CanRead("out/server.key"))
        {
            return;
        }

        var result = await f.Verify("out");
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("FAIL half-entered TLS pair: server.key missing or unreadable", StringComparison.Ordinal);
    }

    [UnixFact]
    [UnsupportedOSPlatform("windows")]
    public async Task A_symbolic_link_in_place_of_a_half_is_not_followed()
    {
        // Arrange
        using var f = new PostgresTlsFixture();

        // Act, Assert
        var minted = await f.Mint("out");
        minted.ShouldNotLeakSecrets();
        minted.ExitCode.ShouldBe(0);
        f.MoveAndLink("out/server.key", "elsewhere.key");
        var result = await f.Verify("out");
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("half-entered TLS pair: server.key missing or unreadable", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("version: 2\nsubject: a\nnames: [192.0.2.1]\ndays: 30\n")]
    [InlineData("version: 1\nsubject: a\n")]
    [InlineData("version: 1\nsubject: a\nnames: []\ndays: 30\n")]
    [InlineData("version: 1\nsubject: a\nnames: [192.0.2.1]\nsurprise: 1\ndays: 30\n")]
    [InlineData("version: 1\nsubject: 'a,CN=b'\nnames: [192.0.2.1]\ndays: 30\n")]
    [InlineData("version: 1\nsubject: a\nnames: ['1']\ndays: 30\n")]
    [InlineData("version: 1\nsubject: a\nnames: [192.0.2.1, 192.0.2.1]\ndays: 30\n")]
    [InlineData("version: 1\nsubject: a\nnames: ['*.example.test']\ndays: 30\n")]
    [InlineData("version: 1\nsubject: a\nnames: [-bad.example.test]\ndays: 30\n")]
    [InlineData("version: 1\nsubject: a\nnames: [192.0.2.1]\ndays: 0\n")]
    [InlineData("version: 1\nsubject: a\nnames: [192.0.2.1]\ndays: 3651\n")]
    [InlineData("version: 1\nsubject: a\nnames: [192.0.2.1]\ndays: ten\n")]
    [InlineData("version: 1\nsubject: a\nnames: [192.0.2.1]\n")]
    public async Task An_invalid_declaration_stops_both_commands_before_any_file_is_touched(string declaration)
    {
        // Arrange
        using var f = new PostgresTlsFixture();

        // Act
        var mint = await f.Mint("out", declaration);

        // Assert
        mint.ShouldNotLeakSecrets();
        mint.ExitCode.ShouldBe(2);
        mint.Output.ShouldContain("Invalid PostgreSQL TLS declaration: ", StringComparison.Ordinal);
        mint.Output.Trim().Split('\n').Length.ShouldBe(1);
        Directory.Exists(f.PathOf("out")).ShouldBeFalse();
        var verify = await f.Verify("out", declaration);
        verify.ShouldNotLeakSecrets();
        verify.ExitCode.ShouldBe(2);
        verify.Output.Trim().Split('\n').Length.ShouldBe(1);
    }

    [Fact]
    public async Task A_declaration_that_does_not_exist_is_reported_without_its_path()
    {
        // Arrange
        using var f = new PostgresTlsFixture();

        // Act
        var result = await f.VerifyWithoutDeclaration("out");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain("Invalid PostgreSQL TLS declaration.", StringComparison.Ordinal);
        result.Output.Trim().Split('\n').Length.ShouldBe(1);
    }

    [Fact]
    public async Task An_output_that_cannot_be_created_fails_without_naming_its_path()
    {
        // Arrange
        using var f = new PostgresTlsFixture();
        f.Put("blocker", "x");

        // Act
        var result = await f.Mint("blocker/out");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("Minting stopped: The output directory cannot be created.", StringComparison.Ordinal);
    }

    [UnixFact]
    [UnsupportedOSPlatform("windows")]
    public async Task A_write_that_fails_says_to_verify_before_use()
    {
        // Arrange
        using var f = new PostgresTlsFixture();
        f.Create("out");
        f.SetMode("out", UnixFileMode.UserRead | UnixFileMode.UserExecute);
        if (f.CanWrite("out"))
        {
            return;
        }

        // Act
        var result = await f.Mint("out");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("Minting stopped: server.crt cannot be written.", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("rsa", "SHA256")]
    [InlineData("rsa", "SHA384")]
    [InlineData("rsa", "SHA512")]
    [InlineData("p384", "SHA384")]
    [InlineData("p521", "SHA512")]
    public async Task An_identity_of_another_algorithm_is_judged_by_the_same_checks(string kind, string hash)
    {
        // Arrange
        using var f = new PostgresTlsFixture();
        var name = new HashAlgorithmName(hash);
        var (certificate, key) = kind switch
        {
            "rsa" => PostgresTlsKeys.Rsa(f.Now, name),
            "p384" => PostgresTlsKeys.Ec(f.Now, ECCurve.NamedCurves.nistP384, name),
            _ => PostgresTlsKeys.Ec(f.Now, ECCurve.NamedCurves.nistP521, name)
        };
        f.Create("out");
        f.Put("out/server.crt", certificate);
        f.Replace("out/server.key", key);

        // Act
        var result = await f.Verify("out");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(0, result.Output);
        result.Output.ShouldContain("self-signed and can be pinned", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_key_and_a_certificate_of_different_algorithms_are_a_mismatch_both_ways()
    {
        // Arrange
        using var f = new PostgresTlsFixture();
        var (rsaCertificate, rsaKey) = PostgresTlsKeys.Rsa(f.Now, HashAlgorithmName.SHA256);

        // Act, Assert
        var mintedEc = await f.Mint("ec");
        mintedEc.ShouldNotLeakSecrets();
        mintedEc.ExitCode.ShouldBe(0);
        f.Create("rsa");
        f.Put("rsa/server.crt", rsaCertificate);
        f.Replace("rsa/server.key", rsaKey);
        f.Copy("server.key", "rsa", "ec");
        var ecCheck = await f.Verify("ec");
        ecCheck.ShouldNotLeakSecrets();
        ecCheck.Output.ShouldContain("FAIL TLS pair mismatch", StringComparison.Ordinal);
        var mintedSecondEc = await f.Mint("ec2");
        mintedSecondEc.ShouldNotLeakSecrets();
        mintedSecondEc.ExitCode.ShouldBe(0);
        f.Copy("server.key", "ec2", "rsa");
        var rsaCheck = await f.Verify("rsa");
        rsaCheck.ShouldNotLeakSecrets();
        rsaCheck.Output.ShouldContain("FAIL TLS pair mismatch", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_certificate_without_any_name_covers_none_of_the_declared_ones()
    {
        // Arrange
        using var f = new PostgresTlsFixture();
        var (certificate, key) = PostgresTlsKeys.Ec(f.Now, ECCurve.NamedCurves.nistP256, HashAlgorithmName.SHA256, withNames: false);
        f.Create("out");
        f.Put("out/server.crt", certificate);
        f.Replace("out/server.key", key);

        // Act
        var result = await f.Verify("out");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("FAIL the certificate does not cover 192.0.2.34, db.example.test", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_signature_algorithm_that_the_check_does_not_know_is_not_a_pinnable_identity()
    {
        // Arrange
        using var f = new PostgresTlsFixture();
        var (certificate, key) = PostgresTlsKeys.Rsa(f.Now, HashAlgorithmName.SHA256, padding: RSASignaturePadding.Pss);
        f.Create("out");
        f.Put("out/server.crt", certificate);
        f.Replace("out/server.key", key);

        // Act
        var result = await f.Verify("out");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("FAIL the certificate is not self-signed by its own key, or its signature is damaged", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_minted_pair_that_does_not_match_is_never_written()
    {
        // Arrange
        using var f = new PostgresTlsFixture();

        // Act
        var result = await f.MintWith("out", static (declaration, now) =>
        {
            using var one = PostgresTlsIdentity.Mint(declaration, now);
            using var two = PostgresTlsIdentity.Mint(declaration, now);
            return PostgresTlsIdentity.Of((byte[])one.Key.Clone(), two.Certificate);
        });

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("The minted pair does not match; nothing was written.", StringComparison.Ordinal);
        Directory.Exists(f.PathOf("out")).ShouldBeFalse();
    }
}
