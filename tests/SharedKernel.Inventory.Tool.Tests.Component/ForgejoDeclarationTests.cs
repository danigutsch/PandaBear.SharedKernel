namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves that a declaration is validated completely before a credential is read or a request is made.</summary>
public sealed class ForgejoDeclarationTests
{
    [Theory]
    [InlineData("version: 1", "version: 2")]
    [InlineData("version: 1", "version: '1'")]
    [InlineData("server: https://forge.test", "server: http://forge.test")]
    [InlineData("server: https://forge.test", "server: https://private@forge.test")]
    [InlineData("server: https://forge.test", "server: https://forge.test/prefix")]
    [InlineData("server: https://forge.test", "server: https://forge.test/?x=1")]
    [InlineData("server: https://forge.test", "server: forge.test")]
    [InlineData("tokenRef: FORGE_TOKEN_REF", "tokenRef: TOKEN=value")]
    [InlineData("tokenRef: FORGE_TOKEN_REF", "tokenRef: two words")]
    [InlineData("requiredApprovals: 1", "requiredApprovals: 101")]
    [InlineData("requiredApprovals: 1", "requiredApprovals: -1")]
    [InlineData("requiredApprovals: 1", "requiredApprovals: many")]
    [InlineData("requiredApprovals: 1", "requiredApprovals: 1\n      applyToAdmins: false")]
    [InlineData("requiredApprovals: 1", "requiredApprovals: 1\n      applyToAdmins: 'true'")]
    [InlineData("requiredApprovals: 1", "requiredApprovals: 1\n      unknownField: true")]
    [InlineData("requiredApprovals: 1", "requiredApprovals: 1\n      branch: ../main")]
    [InlineData("requiredApprovals: 1", "requiredApprovals: 1\n      branch: /main")]
    [InlineData("requiredApprovals: 1", "requiredApprovals: 1\n      branch: main/")]
    [InlineData("- repo: acme/widgets", "- repo: acme/widgets/extra")]
    [InlineData("- repo: acme/widgets", "- repo: acme/scratch")]
    [InlineData("    - \"ci / build (pull_request)\"\n", "    - \"ci / build (pull_request)\"\n        - \"ci / build (pull_request)\"\n")]
    [InlineData("    - \"ci / build (pull_request)\"\n", "    - \" padded \"\n")]
    [InlineData("reason: scratch space with no merge gate", "reason: ~")]
    [InlineData("organization: acme", "organization: 'bad org'")]
    [InlineData("- carol", "- ALICE")]
    [InlineData("access:", "access: !tagged")]
    [InlineData("protection:", "protection: []")]
    [InlineData("      statusChecks:\n        - \"ci / build (pull_request)\"\n      requiredApprovals: 1", "      statusChecks: not-a-list")]
    [InlineData("      statusChecks:\n        - \"ci / build (pull_request)\"\n      requiredApprovals: 1", "      enablePush: true")]
    [InlineData("server: https://forge.test", "server: ftp://forge.test")]
    [InlineData("server: https://forge.test", "server: https://forge.test/#top")]
    [InlineData("server: https://forge.test", "server: 'https://'")]
    [InlineData("      requiredApprovals: 1\n", "      requiredApprovals: 1\n      branch: 'a b'\n")]
    [InlineData("- repo: acme/widgets", "- repo: acme/widgets-with-a-very-long-name-that-goes-on-and-on-and-on-and-on-and-on-and-on-and-on-and-on-and-on-and-on-and-on-and-on-and-on-and-on")]
    [InlineData("- alice", "- alice-with-a-login-that-is-longer-than-forty-characters")]
    [InlineData("- alice", "- 'ali ce'")]
    [InlineData("organization: acme", "organization: ~")]
    [InlineData("reason: scratch space with no merge gate", "reason: 'a very long reason that goes on and on and on and on and on and on and on and on and on and on and on and on and on and on and on and on and on and on and on and on and on and on and on and on and on and on and on and on and on and on and on and on and on and on and on and on and on and on and on and on and on and on and on and on and on and on and on and on and on and on and on and on and on and on and on and on and on and on and on and on and on and on and on and on and on and on and on and on and on and on and on'")]
    [InlineData("  repos:\n    - repo: acme/widgets\n", "  repos: []\n  zz:\n    - repo: acme/widgets\n")]
    [InlineData("  admins:\n    - alice\n    - bob\n    - carol", "  admins: []")]
    [InlineData("  admins:\n    - alice\n    - bob\n    - carol", "  admins:\n    - alice\n    - Alice")]
    [InlineData("  organization: acme\n", "  organization: acme\n  team: 'bad team'\n")]
    [InlineData("  organization: acme\n", "  organization: acme\n  team: Owners\n  extra: 1\n")]
    [InlineData("unprotected:", "unprotected: {}")]
    [InlineData("  unprotected:\n    - repo: acme/scratch\n      reason: scratch space with no merge gate\n", "  unprotected:\n    - repo: acme/scratch\n")]
    [InlineData("requiredApprovals: 1", "requiredApprovals: 1\n      enablePush: maybe")]
    [InlineData("- repo: acme/widgets", "- repo: acme/widgets\n      statusChecks: []\n      requiredApprovals: 0\n    - repo: acme/other")]
    [InlineData("repos:", "repos: !tagged")]
    public async Task Invalid_declarations_never_read_the_credential_or_start_the_transport(string source, string invalid)
    {
        // Arrange
        using var fixture = new ForgejoFixture();

        // Act
        var data = ForgejoFixture.Declaration.Replace(source, invalid, StringComparison.Ordinal);

        // Assert
        data.ShouldNotBe(ForgejoFixture.Declaration);
        foreach (var group in new[] { "protection", "access" })
        {
            var refused = await fixture.Run(group, "apply", data);
            refused.ShouldNotLeakSecrets();
            refused.ExitCode.ShouldBe(2);
        }

        fixture.SecretReads.ShouldBe(0);
        fixture.Transports.ShouldBe(0);
        fixture.Forge.Requests.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("protection")]
    [InlineData("access")]
    public async Task A_command_needs_its_own_section(string group)
    {
        // Arrange
        using var fixture = new ForgejoFixture();
        var declaration = ForgejoFixture.Declaration;
        var protectionAt = declaration.IndexOf("protection:", StringComparison.Ordinal);

        // Act
        var accessAt = declaration.IndexOf("access:", StringComparison.Ordinal);
        var only = group == "protection" ? declaration[..accessAt] : declaration[..protectionAt] + declaration[accessAt..];

        // Assert
        var planned = await fixture.Run(group, "plan", only);
        planned.ShouldNotLeakSecrets();
        planned.ExitCode.ShouldBe(0);
        var other = group == "protection" ? "access" : "protection";
        var result = await fixture.Run(other, "plan", only);
        result.ShouldNotLeakSecrets();
        result.Output.ShouldContain(group == "protection" ? "no access section" : "no protection section", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_byte_order_mark_and_an_explicit_team_are_accepted()
    {
        // Arrange
        using var fixture = new ForgejoFixture();

        // Act
        var declaration = ForgejoFixture.Declaration.Replace("  organization: acme\n", "  organization: acme\n  team: Owners\n", StringComparison.Ordinal);

        // Assert
        var bomPlan = await fixture.Run("access", "plan", declaration, bom: true);
        bomPlan.ShouldNotLeakSecrets();
        bomPlan.ExitCode.ShouldBe(0);
    }

    [Fact]
    public async Task A_loopback_address_may_use_plain_HTTP_and_an_oversized_declaration_is_refused()
    {
        // Arrange
        using var fixture = new ForgejoFixture();

        // Act
        var local = ForgejoFixture.Declaration.Replace("https://forge.test", "http://127.0.0.1:3000", StringComparison.Ordinal);

        // Assert
        var localPlan = await fixture.Run("access", "plan", local);
        localPlan.ShouldNotLeakSecrets();
        localPlan.ExitCode.ShouldBe(0);
        var oversizedPlan = await fixture.Run("access", "plan", ForgejoFixture.Declaration + new string('#', 300_000));
        oversizedPlan.ShouldNotLeakSecrets();
        oversizedPlan.ExitCode.ShouldBe(2);
    }

    [Fact]
    public async Task A_missing_credential_stops_before_the_first_request()
    {
        // Arrange
        using var fixture = new ForgejoFixture();

        // Act, Assert
        var protectionApply = await fixture.Run("protection", "apply", token: null);
        protectionApply.ShouldNotLeakSecrets();
        protectionApply.ExitCode.ShouldBe(2);
        var accessApply = await fixture.Run("access", "apply", token: "  ");
        accessApply.ShouldNotLeakSecrets();
        accessApply.ExitCode.ShouldBe(2);
        fixture.Forge.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task An_absent_or_undecodable_file_is_reported_without_its_path()
    {
        // Act
        var result = await InventoryCommandHarness.Invoke("forgejo", "access", "plan", "--site", "/nonexistent/private-forge.yml");

        // Assert
        result.ExitCode.ShouldBe(2);
        result.Error.ShouldNotContain("private-forge", StringComparison.Ordinal);
    }
}
