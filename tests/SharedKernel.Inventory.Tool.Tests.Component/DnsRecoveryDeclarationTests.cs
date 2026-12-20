namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves that a malformed recovery declaration is refused before any credential is read or request is sent.</summary>
public sealed class DnsRecoveryDeclarationTests
{
    [Theory]
    [InlineData("endpoint: https://dns2.example.test:5443", "endpoint: http://dns2.example.test:5443")]
    [InlineData("endpoint: https://dns2.example.test:5443", "endpoint: https://user:pass@dns2.example.test")]
    [InlineData("endpoint: https://dns2.example.test:5443", "endpoint: https://dns2.example.test/path")]
    [InlineData("passwordRef: RECOVERY_TEST_PASSWORD", "passwordRef: password=secret")]
    [InlineData("version: 1", "version: 2")]
    [InlineData("ttl: 30", "ttl: 86401")]
    [InlineData("ttl: 30", "ttl: abc")]
    [InlineData("owner: recovery-test-v1", "owner: ' padded '")]
    [InlineData("standby: 192.0.2.33", "standby: 192.0.2.033")]
    [InlineData("standby: 192.0.2.33", "standby: 2001:db8::1")]
    [InlineData("primary: 192.0.2.34", "elsewhere: 192.0.2.34")]
    [InlineData("vault: vault.example.test", "vault: localhost")]
    [InlineData("vault: vault.example.test", "vault: bad_name.example.test")]
    [InlineData("auth: auth.example.test", "vault: auth.example.test")]
    [InlineData("auth: auth.example.test", "auth: vault.example.test")]
    [InlineData("  username: admin", "  username: admin\n  extra: 1")]
    [InlineData("names:\n  vault: vault.example.test\n  auth: auth.example.test", "names: []")]
    public async Task A_malformed_declaration_is_refused_without_a_credential_or_a_request(string original, string replacement)
    {
        // Arrange
        using var fixture = new DnsRecoveryFixture();

        // Act
        var declaration = DnsRecoveryFixture.Declaration.Replace(original, replacement, StringComparison.Ordinal);

        // Assert
        declaration.ShouldNotBe(DnsRecoveryFixture.Declaration);

        var result = await fixture.Run("plan", declaration: declaration);

        result.Exit.ShouldBe(2);
        result.Error.ShouldContain("Invalid recovery DNS declaration", StringComparison.Ordinal);
        fixture.Reads.ShouldBeEmpty();
        fixture.Server.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task Loopback_HTTP_is_accepted_for_a_tunnel()
    {
        // Arrange
        using var fixture = new DnsRecoveryFixture();
        var declaration = DnsRecoveryFixture.Declaration.Replace("https://dns2.example.test:5443", "http://127.0.0.1:5380", StringComparison.Ordinal);

        // Act
        var result = await fixture.Run("plan", declaration: declaration);

        // Assert
        result.Exit.ShouldBe(0, result.Error);
    }
}
