namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves that token verification asks the WebDAV endpoint and reports a working token, or after a revoke a refused one.</summary>
public sealed class OpenCloudVerifyTests
{
    [Fact]
    public async Task A_working_token_authenticates_a_webdav_request_as_its_account()
    {
        // Arrange
        using var fixture = new OpenCloudFixture();
        var token = fixture.Server.Issue("alice");

        // Act
        var result = await fixture.Verify("alice", token);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldSucceed();
        result.Output.ShouldContain("authenticates", StringComparison.Ordinal);
        var request = fixture.Server.Requests.ShouldHaveSingleItem();
        request.Method.ShouldBe("PROPFIND");
        request.Account.ShouldBe("alice");
        fixture.Switch.Steps.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_token_of_another_account_does_not_authenticate()
    {
        // Arrange
        using var fixture = new OpenCloudFixture();
        var token = fixture.Server.Issue("bob");

        // Act
        var result = await fixture.Verify("alice", token);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldFail(1, "does not authenticate");
    }

    [Fact]
    public async Task A_revoked_token_is_required_to_be_refused()
    {
        // Arrange
        using var fixture = new OpenCloudFixture();

        // Act
        var result = await fixture.Verify("alice", "revoked credential", revoked: true);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldSucceed();
        result.Output.ShouldContain("is refused", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_token_that_still_works_fails_the_revoked_check()
    {
        // Arrange
        using var fixture = new OpenCloudFixture();
        var token = fixture.Server.Issue("alice");

        // Act
        var result = await fixture.Verify("alice", token, revoked: true);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldFail(1, "may still authenticate");
    }

    [Fact]
    public async Task A_lost_connection_is_never_read_as_a_refusal()
    {
        // Arrange
        using var fixture = new OpenCloudFixture();
        fixture.Server.Faults.Add("PROPFIND /remote.php/webdav/");

        // Act
        var result = await fixture.Verify("alice", "any", revoked: true);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public async Task A_missing_token_reference_is_reported_without_a_request(string? token)
    {
        // Arrange
        using var fixture = new OpenCloudFixture();

        // Act
        var result = await fixture.Verify("alice", token);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldFail(2, "MISSING");
        fixture.Server.Requests.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("alice", "9bad")]
    [InlineData("alice", "has-dash")]
    [InlineData("a:b", "OC_PROOF_TOKEN")]
    public async Task An_invalid_account_or_reference_is_refused_without_a_request(string user, string reference)
    {
        // Arrange
        using var fixture = new OpenCloudFixture();

        // Act
        var result = await fixture.Verify(user, "token", reference: reference);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldBeRefusedBeforeAnyRequest(fixture.Server);
    }

    [Fact]
    public async Task Verification_needs_a_valid_declaration()
    {
        // Arrange
        using var fixture = new OpenCloudFixture();
        fixture.Environment["OC_PROOF_TOKEN"] = "token";

        // Act
        var result = await fixture.Run("token", "verify", "--site", await fixture.Write("bad.yml", "version: 2\n"), "--user", "alice", "--token-env", "OC_PROOF_TOKEN");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldFail(2, "Invalid OpenCloud token declaration");
        fixture.Server.Requests.ShouldBeEmpty();
    }
}
