namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves that every malformed token declaration is refused before a credential is read or a command or request is made.</summary>
public sealed class OpenCloudDeclarationTests
{
    [Theory]
    [InlineData("version: 2\n")]
    [InlineData("")]
    [InlineData("not: a declaration\n")]
    [InlineData("server: http://cloud.example.test/")]
    public async Task Garbage_is_refused(string text)
    {
        // Act
        using var fixture = new OpenCloudFixture();

        // Assert
        var refused = await fixture.Mint("alice", declaration: text);
        refused.ShouldBeRefusedAsInvalid(fixture);
    }

    [Theory]
    [InlineData("server: https://cloud.example.test/", "server: http://cloud.example.test/")]
    [InlineData("server: https://cloud.example.test/", "server: https://user:pw@cloud.example.test/")]
    [InlineData("server: https://cloud.example.test/", "server: https://cloud.example.test/path")]
    [InlineData("server: https://cloud.example.test/", "server: https://cloud.example.test/?q=1")]
    [InlineData("server: https://cloud.example.test/", "server: ftp://cloud.example.test/")]
    [InlineData("tokenRef: OC_ADMIN_TOKEN", "tokenRef: some-token=value")]
    [InlineData("tokenRef: OC_ADMIN_TOKEN", "tokenRef: 1TOKEN")]
    [InlineData("username: admin", "username: \"ad:min\"")]
    [InlineData("roster: [alice, bob]", "roster: []")]
    [InlineData("roster: [alice, bob]", "roster: [alice, alice]")]
    [InlineData("roster: [alice, bob]", "roster: [\"a b\"]")]
    [InlineData("expiry: 24h", "expiry: 24d")]
    [InlineData("expiry: 24h", "expiry: 0h")]
    [InlineData("expiry: 24h", "expiry: h")]
    [InlineData("expiry: 24h", "expiry: 99999999h")]
    [InlineData("  enable:\n    - [switchctl, apply, \"on\"]\n    - [switchctl, restart]\n", "  enable: []\n")]
    [InlineData("  enable:\n    - [switchctl, apply, \"on\"]\n    - [switchctl, restart]\n", "  enable:\n    - []\n")]
    [InlineData("  disable:\n    - [switchctl, apply, \"off\"]\n    - [switchctl, restart]", "  disable:\n    - [switchctl, apply, \"off\"]\n    - [switchctl, restart]\n    - [a]\n    - [b]\n    - [c]\n    - [d]")]
    [InlineData("  disable:\n    - [switchctl, apply, \"off\"]\n    - [switchctl, restart]", "  disable: switchctl")]
    [InlineData("impersonation:\n", "unexpected: 1\nimpersonation:\n")]
    public async Task A_malformed_field_is_refused(string valid, string replacement)
    {
        // Act
        using var fixture = new OpenCloudFixture();

        // Assert
        var refused = await fixture.Mint("alice", declaration: OpenCloudFixture.Declaration.Replace(valid, replacement, StringComparison.Ordinal));
        refused.ShouldBeRefusedAsInvalid(fixture);
    }

    [Fact]
    public async Task A_loopback_HTTP_server_is_accepted_for_a_scratch_instance()
    {
        // Arrange
        using var fixture = new OpenCloudFixture();

        // Act
        var result = await fixture.Mint("alice", declaration: OpenCloudFixture.Declaration.Replace("https://cloud.example.test/", "http://127.0.0.1:9200/", StringComparison.Ordinal));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldSucceed();
        fixture.Server.Requests.ShouldNotBeEmpty();
    }

    [Fact]
    public async Task An_oversized_or_missing_declaration_is_refused()
    {
        // Arrange
        using var fixture = new OpenCloudFixture();

        var oversized = await fixture.Run("token", "mint", "--site", await fixture.Write("big.yml", new string('#', 70_000)), "--user", "alice", "--output", fixture.InDirectory("a.token"));
        oversized.ShouldNotLeakSecrets();

        // Act
        var missing = await fixture.Run("token", "mint", "--site", fixture.InDirectory("absent.yml"), "--user", "alice", "--output", fixture.InDirectory("a.token"));

        // Assert
        missing.ShouldNotLeakSecrets();
        oversized.ExitCode.ShouldBe(2);
        missing.ShouldBeRefusedBeforeAnyRequest(fixture.Server);
        fixture.Switch.Steps.ShouldBeEmpty();
    }

    [Fact]
    public async Task The_commands_are_listed_under_the_opencloud_group()
    {
        // Act
        var (exit, output, error) = await InventoryCommandHarness.Invoke("opencloud", "--help");

        // Assert
        exit.ShouldBe(0, error);
        output.ShouldContain("token", StringComparison.Ordinal);
        output.ShouldContain("restore", StringComparison.Ordinal);
        var help = await InventoryCommandHarness.Invoke("opencloud", "token", "--help");
        help.Output.ShouldContain("revoke", StringComparison.Ordinal);
    }
}
