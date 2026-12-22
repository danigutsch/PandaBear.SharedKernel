namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves that a declaration is validated completely before a credential is read or a request is made.</summary>
public sealed class AuthentikDeclarationTests
{
    [Theory]
    [InlineData("version: 1", "version: 2")]
    [InlineData("version: 1", "version: '1'")]
    [InlineData("server: https://auth.test", "server: http://auth.test")]
    [InlineData("server: https://auth.test", "server: https://private@auth.test")]
    [InlineData("server: https://auth.test", "server: https://auth.test/prefix")]
    [InlineData("server: https://auth.test", "server: https://auth.test/?x=1")]
    [InlineData("server: https://auth.test", "server: auth.test")]
    [InlineData("tokenRef: AK_TOKEN_REF", "tokenRef: TOKEN=value")]
    [InlineData("tokenRef: AK_TOKEN_REF", "tokenRef: two words")]
    [InlineData("tokenRef: AK_TOKEN_REF", "tokenRef: AK_TOKEN_REF\nextra: 1")]
    [InlineData("audit:", "audit: !tagged")]
    [InlineData("audit:", "audit: []")]
    [InlineData("  declared:\n", "  declared: []\n  surprise: 1\n")]
    [InlineData("    group:\n", "    surprise:\n      - x\n    group:\n")]
    [InlineData("    group:\n      - ops-team\n", "    group:\n      - ops-team\n      - ops-team\n")]
    [InlineData("    group:\n      - ops-team\n", "    group: ops-team\n")]
    [InlineData("      - ops-team\n", "      - ' padded '\n")]
    [InlineData("      - ops-team\n", "      - ~\n")]
    [InlineData("      - ops-team\n", "      - 'a very long identity that goes on and on and on and on and on and on and on and on and on and on and on and on and on and on and on and on and on and on and on and on and on and on and on and on and on and on and on and on and on and on and on and on and on and on and on'\n")]
    [InlineData("      reason: made in the console before blueprints existed", "      reason: ~")]
    [InlineData("      reason: made in the console before blueprints existed", "      reason: ''")]
    [InlineData("      reason: made in the console before blueprints existed", "      reason: made in the console before blueprints existed\n      extra: 1")]
    [InlineData("    - kind: brand", "    - kind: notAKind")]
    [InlineData("    - kind: brand\n      identity: console.test\n      reason: made in the console before blueprints existed", "    - kind: brand\n      identity: console.test\n      reason: made in the console before blueprints existed\n    - kind: brand\n      identity: console.test\n      reason: again")]
    [InlineData("    - kind: brand\n      identity: console.test", "    - kind: brand")]
    [InlineData("  liveOnly:\n", "  liveOnly: nothing\n  zz:\n")]
    [InlineData("blueprints:", "blueprints: !tagged")]
    [InlineData("  pathPrefix: custom/", "  pathPrefix: custom")]
    [InlineData("  pathPrefix: custom/", "  pathPrefix: /custom/")]
    [InlineData("  pathPrefix: custom/", "  pathPrefix: ../")]
    [InlineData("  instances:\n    - custom/groups.yaml", "  unknown: 1\n  instances:\n    - custom/groups.yaml")]
    [InlineData("  pathPrefix: custom/\n", "")]
    [InlineData("  instances:\n    - custom/groups.yaml\n    - custom/apps.yaml", "  instances: []")]
    [InlineData("- custom/apps.yaml", "- custom/groups.yaml")]
    [InlineData("- custom/apps.yaml", "- system/apps.yaml")]
    [InlineData("- custom/apps.yaml", "- custom/../apps.yaml")]
    [InlineData("- custom/apps.yaml", "- custom//apps.yaml")]
    [InlineData("- custom/apps.yaml", "- custom/")]
    [InlineData("- custom/apps.yaml", "- custom/dir/")]
    [InlineData("- custom/apps.yaml", "- 'custom/a b.yaml'")]
    [InlineData("- custom/apps.yaml", "- custom/apps.yaml?x=1")]
    public async Task Invalid_declarations_never_read_the_credential_or_start_the_transport(string source, string invalid)
    {
        // Arrange
        using var f = new AuthentikFixture();

        // Act
        var data = AuthentikFixture.Declaration.Replace(source, invalid, StringComparison.Ordinal);

        // Assert
        data.ShouldNotBe(AuthentikFixture.Declaration);
        foreach (var group in new[] { "audit", "blueprints" })
        {
            var run = await f.Run(group, group == "audit" ? "verify" : "apply", data);
            run.ShouldNotLeakSecrets();
            run.ExitCode.ShouldBe(2);
        }

        f.SecretReads.ShouldBe(0);
        f.Transports.ShouldBe(0);
        f.Server.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_byte_order_mark_and_a_custom_prefix_are_accepted()
    {
        // Arrange
        using var f = new AuthentikFixture();
        var declaration = AuthentikFixture.Declaration.Replace("custom/", "lab/", StringComparison.Ordinal).Replace("lab/apps.yaml", "lab/team-a/some_file.yaml", StringComparison.Ordinal);
        await File.WriteAllBytesAsync(f.PathOf("private-authentik.yml"), [.. System.Text.Encoding.UTF8.GetPreamble(), .. System.Text.Encoding.UTF8.GetBytes(declaration)], TestContext.Current.CancellationToken);
        f.Server.AddBlueprint("lab/groups.yaml");
        f.Server.AddBlueprint("lab/team-a/some_file.yaml");

        // Act, Assert
        var planned = await f.Run("blueprints", "plan", declared: false);
        planned.ShouldNotLeakSecrets();
        planned.ExitCode.ShouldBe(0);
    }

    [Fact]
    public async Task A_declaration_larger_than_the_limit_is_refused()
    {
        // Arrange
        using var f = new AuthentikFixture();
        var huge = AuthentikFixture.Declaration + "\n# " + new string('x', 300_000);

        // Act
        var result = await f.Run("audit", "verify", huge);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain("larger than 256 KiB", StringComparison.Ordinal);
        f.Transports.ShouldBe(0);
    }
}
