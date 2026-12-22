namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Pins that the token check refuses a bad declaration or bad inputs before any credential is read and before any request is made.</summary>
public sealed class OpenCloudVerifyInputTests
{
    private const string Refusal = "Supply a valid account name, a token environment variable name and a positive, finite per-request timeout.\n";

    [Fact]
    public async Task An_invalid_declaration_reads_no_token_and_makes_no_request()
    {
        // Arrange
        using var fixture = new OpenCloudFixture();
        var site = await fixture.Write("bad.yml", "not: a declaration\n");

        // Act
        var result = await fixture.Run("token", "verify", "--site", site, "--user", "alice", "--token-env", "OC_PROOF_TOKEN");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldBeRefusedWithoutStandardOutput();
        result.Error.ShouldContain("Invalid OpenCloud token declaration", StringComparison.Ordinal);
        fixture.Reads.ShouldBeEmpty();
        fixture.Server.Requests.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("bad user", "OC_PROOF_TOKEN", "30")]
    [InlineData("alice", "not a variable", "30")]
    [InlineData("alice", "OC_PROOF_TOKEN", "0")]
    [InlineData("alice", "OC_PROOF_TOKEN", "-5")]
    [InlineData("alice", "OC_PROOF_TOKEN", "NaN")]
    [InlineData("alice", "OC_PROOF_TOKEN", "Infinity")]
    public async Task A_bad_account_variable_name_or_timeout_is_refused_with_one_exact_line_and_nothing_is_read_or_sent(string user, string reference, string timeout)
    {
        // Arrange
        using var fixture = new OpenCloudFixture();
        var site = await fixture.Write("token.yml", OpenCloudFixture.Declaration);

        // Act
        var result = await fixture.Run("token", "verify", "--site", site, "--user", user, "--token-env", reference, "--timeout", timeout);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldBeRefusedWithoutStandardOutput();
        result.Error.ShouldBe(Refusal);
        fixture.Reads.ShouldBeEmpty();
        fixture.Server.Requests.ShouldBeEmpty();
    }
}
