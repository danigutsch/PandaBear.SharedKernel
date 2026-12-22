namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves that a malformed heartbeat declaration is refused before any credential is read or request is sent.</summary>
public sealed class HeartbeatDeclarationTests
{
    [Theory]
    [InlineData("endpoint: https://status.example.test", "endpoint: http://status.example.test")]
    [InlineData("endpoint: https://status.example.test", "endpoint: https://u:p@status.example.test")]
    [InlineData("endpoint: https://status.example.test", "endpoint: https://status.example.test/base")]
    [InlineData("tokenRef: HEARTBEAT_TEST_TOKEN", "tokenRef: TOKEN=abc")]
    [InlineData("services: [vaultwarden, authentik]", "services: []")]
    [InlineData("services: [vaultwarden, authentik]", "services: [vaultwarden, vaultwarden]")]
    [InlineData("services: [vaultwarden, authentik]", "services: [vault_warden]")]
    [InlineData("version: 1", "version: 2")]
    [InlineData("group: recovery", "group: bad_group")]
    [InlineData("\ngroup: recovery", "")]
    public async Task A_malformed_declaration_sends_nothing(string original, string replacement)
    {
        // Arrange
        using var fixture = new HeartbeatFixture();

        // Act
        var result = await fixture.Run(declaration: HeartbeatFixture.Declaration.Replace(original, replacement, StringComparison.Ordinal));

        // Assert
        result.ShouldNotLeakSecrets();
        result.Exit.ShouldBe(2);
        result.Error.ShouldContain("Invalid heartbeat declaration", StringComparison.Ordinal);
        fixture.Server.Requests.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("address: 192.0.2.033")]
    [InlineData("address: not-an-address")]
    [InlineData("extra: 1")]
    public async Task An_invalid_optional_field_sends_nothing(string line)
    {
        // Arrange
        using var fixture = new HeartbeatFixture();

        // Act
        var result = await fixture.Run(declaration: HeartbeatFixture.Declaration + "\n" + line + "\n");

        // Assert
        result.ShouldNotLeakSecrets();
        result.Exit.ShouldBe(2);
        fixture.Server.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_valid_pinned_address_is_accepted()
    {
        // Arrange
        using var fixture = new HeartbeatFixture();

        // Act
        var result = await fixture.Run(declaration: HeartbeatFixture.Declaration + "\naddress: 192.0.2.33\n");

        // Assert
        result.ShouldNotLeakSecrets();
        result.Exit.ShouldBe(0, result.Error);
    }
}
