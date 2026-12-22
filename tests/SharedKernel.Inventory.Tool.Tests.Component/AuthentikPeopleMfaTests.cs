namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves that the administrator second-factor gate reads TOTP and passkey devices and fails only when it is required to.</summary>
public sealed class AuthentikPeopleMfaTests
{
    [Fact]
    public async Task An_administrator_without_a_confirmed_device_is_a_note_and_fails_only_when_required()
    {
        // Arrange
        using var f = AuthentikPeopleFixture.Converged();
        f.Server.AddDevice("totp", "alice", confirmed: false);

        // Act
        var noted = await f.Run("verify");

        // Assert
        noted.ShouldNotLeakSecrets();
        noted.ExitCode.ShouldBe(0, noted.Output);
        noted.Output.ShouldContain("NOTE alice: admins member without a confirmed second factor", StringComparison.Ordinal);
        var required = await f.Run("verify", extra: ["--require-admin-mfa"]);
        required.ShouldNotLeakSecrets();
        required.ExitCode.ShouldBe(1);
        required.Output.ShouldContain("DRIFT alice: admins member without a confirmed second factor", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("totp")]
    [InlineData("webauthn")]
    public async Task A_confirmed_totp_or_passkey_device_satisfies_the_gate(string endpoint)
    {
        // Arrange
        using var f = AuthentikPeopleFixture.Converged();
        f.Server.AddDevice(endpoint, "alice");

        // Act
        var result = await f.Run("verify", extra: ["--require-admin-mfa"]);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(0, result.Output);
        result.Output.ShouldContain("OK every admins member has a confirmed second factor", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Requiring_the_gate_without_a_declared_admin_group_fails_before_any_change()
    {
        // Arrange
        using var f = new AuthentikPeopleFixture();

        // Act
        var result = await f.Run("verify", AuthentikPeopleFixture.Declaration.Replace("  adminGroup: admins\n", string.Empty, StringComparison.Ordinal), ["--require-admin-mfa"]);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain("needs people.adminGroup", StringComparison.Ordinal);
        f.Server.Requests.Where(static r => r.Method != "GET").ShouldBeEmpty();
    }

    [Fact]
    public async Task Without_an_admin_group_verify_makes_no_device_request()
    {
        // Arrange
        using var f = AuthentikPeopleFixture.Converged();

        // Act
        var result = await f.Run("verify", AuthentikPeopleFixture.Declaration.Replace("  adminGroup: admins\n", string.Empty, StringComparison.Ordinal));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(0, result.Output);
        f.Server.Requests.ShouldNotContain(static r => r.Path.Contains("authenticators", StringComparison.Ordinal));
    }
}
