namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves that both smoke declarations are validated completely before a credential is read or a request is made.</summary>
public sealed class SmokeDeclarationTests
{
    [Theory]
    [InlineData("version: 1", "version: 2")]
    [InlineData("version: 1", "version: '1'")]
    [InlineData("server: https://auth.test", "server: http://auth.test")]
    [InlineData("server: https://auth.test", "server: https://user@auth.test")]
    [InlineData("server: https://auth.test", "server: https://auth.test/prefix")]
    [InlineData("server: https://auth.test", "server: https://auth.test/?x=1")]
    [InlineData("server: https://auth.test", "server: auth.test")]
    [InlineData("slug: app-one", "slug: 'app one'")]
    [InlineData("slug: app-one", "slug: ../app")]
    [InlineData("clientId: client-one", "clientId: ~")]
    [InlineData("redirectUri: https://app.test/callback", "redirectUri: http://app.test/callback")]
    [InlineData("redirectUri: https://app.test/callback", "redirectUri: https://app.test/callback?x=1")]
    [InlineData("redirectUri: https://app.test/callback", "redirectUri: https://app.test/callback#x")]
    [InlineData("redirectUri: https://app.test/callback", "redirectUri: https://u:p@app.test/callback")]
    [InlineData("redirectUri: https://app.test/callback", "redirectUri: https://app.test/callback\n    scope: openid")]
    [InlineData("applications:\n  - slug: app-one\n    clientId: client-one\n    redirectUri: https://app.test/callback\n", "applications: []\n")]
    [InlineData("  - https://app.test/\n", "  - https://app.test/\n  - https://app.test/\n")]
    [InlineData("  - https://app.test/\n", "  - https://app.test/x\n")]
    [InlineData("slug: app-one\n    clientId: client-one", "slug: app-one\n    clientId: client-one\n    redirectUri: https://app.test/callback\n  - slug: app-one\n    clientId: client-one")]
    [InlineData("clientId: client-one", "clientId: a-client-id-that-is-far-too-long-a-client-id-that-is-far-too-long-a-client-id-that-is-far-too-long-a-client-id-that-is-far-too-long-a-client-id")]
    [InlineData("user: akadmin", "user: a-user-name-that-is-far-too-long-a-user-name-that-is-far-too-long-a-user-name-that-is-far-too-long")]
    [InlineData("passwordRef: BREAK_GLASS_REF", "passwordRef: PASSWORD=hunter2")]
    [InlineData("passwordRef: BREAK_GLASS_REF", "passwordRef: two words")]
    [InlineData("passwordRef: BREAK_GLASS_REF", "password: hunter2")]
    [InlineData("user: akadmin", "user: 'bad user'")]
    [InlineData("user: akadmin", "user: ~")]
    [InlineData("breakGlass:", "breakGlass: !tagged")]
    [InlineData("breakGlass:", "unknown: 1\nbreakGlass:")]
    public async Task Invalid_authentik_declarations_never_read_a_credential_or_start_the_transport(string source, string invalid)
    {
        // Arrange
        using var fixture = new AuthentikSmokeFixture();

        // Act
        var data = AuthentikSmokeFixture.Declaration.Replace(source, invalid, StringComparison.Ordinal);

        // Assert
        data.ShouldNotBe(AuthentikSmokeFixture.Declaration);
        var result = await fixture.Run(data);
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain("Invalid Authentik smoke declaration", StringComparison.Ordinal);
        fixture.SecretReads.ShouldBe(0);
        fixture.Transports.ShouldBe(0);
        fixture.Server.Requests.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("version: 1", "version: 2")]
    [InlineData("server: https://forge.test", "server: http://forge.test")]
    [InlineData("server: https://forge.test", "server: https://forge.test/x")]
    [InlineData("metricsRequireBearer: true", "metricsRequireBearer: yes")]
    [InlineData("provider: https://auth.test", "provider: http://auth.test")]
    [InlineData("slug: forge", "slug: 'a b'")]
    [InlineData("source: idp", "source: idp/x")]
    [InlineData("clientId: forge-client", "clientId: ~")]
    [InlineData("secretRef: SSO_SECRET_REF", "secretRef: SECRET=abc")]
    [InlineData("secretRef: SSO_SECRET_REF", "secret: abc")]
    [InlineData("oidc:", "oidc: !tagged")]
    [InlineData("passwordRef: ADMIN_REF", "passwordRef: ADMIN REF")]
    [InlineData("user: forge-admin", "user: 'a:b'")]
    [InlineData("breakGlass:", "extra: 1\nbreakGlass:")]
    public async Task Invalid_forgejo_declarations_never_read_a_credential_or_start_the_transport(string source, string invalid)
    {
        // Arrange
        using var fixture = new ForgejoSmokeFixture();

        // Act
        var data = ForgejoSmokeFixture.Declaration.Replace(source, invalid, StringComparison.Ordinal);

        // Assert
        data.ShouldNotBe(ForgejoSmokeFixture.Declaration);
        var result = await fixture.Run(data);
        result.ShouldNotLeakSecrets();
        result.ShouldRefuseForgejoSmokeDeclarationUnused(fixture);
        fixture.Forge.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_missing_file_and_an_oversized_file_are_refused_without_a_request()
    {
        // Arrange
        using var fixture = new AuthentikSmokeFixture();

        // Act
        var oversized = await fixture.Run("version: 1\n# " + new string('x', 300_000));

        // Assert
        oversized.ShouldNotLeakSecrets();
        oversized.ExitCode.ShouldBe(2);
        oversized.Output.ShouldContain("larger than 256 KiB", StringComparison.Ordinal);
        fixture.Transports.ShouldBe(0);
    }

    [Fact]
    public async Task A_missing_declaration_is_refused_without_a_request_or_a_credential()
    {
        // Arrange
        using var authentik = new AuthentikSmokeFixture();

        // Act
        var first = await authentik.Run(missing: true);

        // Assert
        first.ShouldNotLeakSecrets();
        first.ExitCode.ShouldBe(2);
        first.Output.ShouldContain("Invalid Authentik smoke declaration.", StringComparison.Ordinal);
        using var forgejo = new ForgejoSmokeFixture();
        var second = await forgejo.Run(missing: true);
        second.ShouldNotLeakSecrets();
        second.ExitCode.ShouldBe(2);
        second.Output.ShouldContain("Invalid Forgejo smoke declaration.", StringComparison.Ordinal);
        new[] { authentik.Transports, authentik.SecretReads, forgejo.Transports, forgejo.SecretReads }.ShouldBe([0, 0, 0, 0]);
    }

    [Fact]
    public async Task A_declaration_with_a_byte_order_mark_is_read()
    {
        // Arrange
        using var fixture = new ForgejoSmokeFixture();

        // Act, Assert
        var smokeRun = await fixture.Run("\uFEFF" + ForgejoSmokeFixture.Declaration);
        smokeRun.ShouldNotLeakSecrets();
        smokeRun.ExitCode.ShouldBe(0);
    }

    [Fact]
    public async Task The_real_transport_and_the_real_environment_report_a_refused_connection_as_no_answer_and_an_unset_variable_as_unproven()
    {
        // Arrange
        using var authentik = new AuthentikSmokeFixture();

        // Act
        var first = await authentik.Run(AuthentikSmokeFixture.Declaration.Replace("https://auth.test", "http://127.0.0.1:1", StringComparison.Ordinal), "2", real: true);

        // Assert
        first.ShouldNotLeakSecrets();
        first.ExitCode.ShouldBe(2);
        first.Output.ShouldContain("FAIL http://127.0.0.1:1/-/health/live/: no answer within the deadline", StringComparison.Ordinal);
        first.Output.ShouldContain("UNPROVEN cannot resolve the default flow", StringComparison.Ordinal);
        using var forgejo = new ForgejoSmokeFixture();
        var second = await forgejo.Run(ForgejoSmokeFixture.Declaration.Replace("https://forge.test", "http://127.0.0.1:1", StringComparison.Ordinal), "2", real: true);
        second.ShouldNotLeakSecrets();
        second.ExitCode.ShouldBe(2);
        second.Output.ShouldContain("the variable ADMIN_REF is not set or is a placeholder", StringComparison.Ordinal);
    }
}
