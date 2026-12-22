namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves that a declared account and its token reference are validated, with the reason, before any credential is read or request is sent.</summary>
public sealed class AccountCredentialTests
{
    private const string AccountMessage = "account must name the username the token belongs to.";
    private const string FieldMessage = "Invalid site declaration field.";
    private const string ReferenceMessage = "tokenRef must name an environment variable, not hold a token.";

    [Theory]
    [InlineData("account: ''", FieldMessage)]
    [InlineData("account: bad name", AccountMessage)]
    [InlineData("account: \"tab\\there\"", FieldMessage)]
    [InlineData("account: \"bell\\u0007here\"", FieldMessage)]
    [InlineData("tokenRef: TOKEN=value", ReferenceMessage)]
    [InlineData("tokenRef: two words", ReferenceMessage)]
    public async Task Authentik_refuses_an_unusable_account_or_reference_with_the_reason(string replacement, string message)
    {
        // Arrange
        ArgumentNullException.ThrowIfNull(replacement);
        using var f = new AuthentikFixture();
        var from = replacement.StartsWith("account", StringComparison.Ordinal) ? "account: operator-example" : "tokenRef: AK_TOKEN_REF";

        // Act
        var result = await f.Run("audit", "verify", AuthentikFixture.Declaration.Replace(from, replacement, StringComparison.Ordinal));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(2);
        result.Output.Trim().ShouldBe("Invalid Authentik site declaration: " + message);
        f.SecretReads.ShouldBe(0);
        f.Server.Requests.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("account: ''", FieldMessage)]
    [InlineData("account: bad name", AccountMessage)]
    [InlineData("account: \"tab\\there\"", FieldMessage)]
    [InlineData("account: \"bell\\u0007here\"", FieldMessage)]
    [InlineData("tokenRef: TOKEN=value", ReferenceMessage)]
    [InlineData("tokenRef: two words", ReferenceMessage)]
    public async Task Forgejo_refuses_an_unusable_account_or_reference_with_the_reason(string replacement, string message)
    {
        // Arrange
        ArgumentNullException.ThrowIfNull(replacement);
        using var f = new ForgejoFixture();
        var from = replacement.StartsWith("account", StringComparison.Ordinal) ? "account: operator-example" : "tokenRef: FORGE_TOKEN_REF";

        // Act
        var result = await f.Run("protection", "plan", ForgejoFixture.Declaration.Replace(from, replacement, StringComparison.Ordinal));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(2);
        result.Output.Trim().ShouldBe("Invalid Forgejo site declaration: " + message);
        f.SecretReads.ShouldBe(0);
        f.Forge.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_declaration_without_an_operator_is_refused_by_both_services()
    {
        // Arrange
        using var authentik = new AuthentikFixture();

        // Act
        var noAuthentik = AuthentikFixture.Declaration.Replace("operator:\n  account: operator-example\n  tokenRef: AK_TOKEN_REF\n", string.Empty, StringComparison.Ordinal);

        // Assert
        noAuthentik.ShouldNotBe(AuthentikFixture.Declaration);
        var auditVerification = await authentik.Run("audit", "verify", noAuthentik);
        auditVerification.ShouldNotLeakSecrets();
        auditVerification.ExitCode.ShouldBe(2);
        using var forgejo = new ForgejoFixture();
        var noForgejo = ForgejoFixture.Declaration.Replace("operator:\n  account: operator-example\n  tokenRef: FORGE_TOKEN_REF\n", string.Empty, StringComparison.Ordinal);
        noForgejo.ShouldNotBe(ForgejoFixture.Declaration);
        var protectionPlan = await forgejo.Run("protection", "plan", noForgejo);
        protectionPlan.ShouldNotLeakSecrets();
        protectionPlan.ExitCode.ShouldBe(2);
        authentik.Server.Requests.ShouldBeEmpty();
        forgejo.Forge.Requests.ShouldBeEmpty();
    }
}
