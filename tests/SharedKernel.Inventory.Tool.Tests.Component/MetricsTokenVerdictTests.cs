using System.Net;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Pins the exact operator verdicts, option contract and generated-user handling of the metrics token commands.</summary>
public sealed class MetricsTokenVerdictTests
{
    [Fact]
    public async Task A_proven_mint_prints_exactly_one_verdict_line_and_nothing_else()
    {
        // Arrange
        using var fixture = new MetricsTokenFixture();

        // Act
        var result = await fixture.Mint();

        // Assert
        result.ShouldNotLeakSecrets();
        result.Output.ShouldBe("OK The token reads metrics, is refused Settings and Administration and was written to the output file.\n");
        result.Error.ShouldBe(string.Empty);
    }

    [Fact]
    public async Task A_proven_verify_prints_exactly_one_verdict_line_and_nothing_else()
    {
        // Arrange
        using var fixture = new MetricsTokenFixture();
        var token = fixture.Server.Issue("metrics");

        // Act
        var result = await fixture.Verify(token);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldSucceed();
        result.Output.ShouldBe("OK The token reads metrics and is refused Settings and Administration.\n");
        result.Error.ShouldBe(string.Empty);
    }

    [Theory]
    [InlineData("cannot_read_metrics", "FAIL The token cannot read the metrics endpoint. The token was not kept.\n")]
    [InlineData("reaches_administration", "FAIL The token can read Settings or Administration, so its user holds more than view-only rights. The token was not kept.\n")]
    public async Task A_refused_mint_names_the_flaw_then_confirms_the_cleanup_on_the_error_stream(string flaw, string verdict)
    {
        // Arrange
        using var fixture = new MetricsTokenFixture();
        fixture.Server.MayReadMetrics = flaw != "cannot_read_metrics";
        fixture.Server.MayReadAdministration = flaw == "reaches_administration";

        // Act
        var result = await fixture.Mint();

        // Assert
        result.ShouldNotLeakSecrets();
        result.Output.ShouldBe(string.Empty);
        result.Error.ShouldBe(verdict + "The token was revoked and the user created by this run was deleted.\n");
    }

    [Theory]
    [InlineData("cannot_read_metrics", "The token cannot read the metrics endpoint.\n")]
    [InlineData("reaches_administration", "The token can read Settings or Administration, so its user holds more than view-only rights.\n")]
    public async Task A_refused_verify_prints_the_flaw_on_the_error_stream_only(string flaw, string verdict)
    {
        // Arrange
        using var fixture = new MetricsTokenFixture();
        fixture.Server.MayReadMetrics = flaw != "cannot_read_metrics";
        fixture.Server.MayReadAdministration = flaw == "reaches_administration";
        var token = fixture.Server.Issue("metrics");

        // Act
        var result = await fixture.Verify(token);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldBe(string.Empty);
        result.Error.ShouldBe(verdict);
    }

    [Fact]
    public async Task The_generated_password_reaches_the_server_for_the_new_user_only()
    {
        // Arrange
        using var fixture = new MetricsTokenFixture();

        // Act
        var mintRun = await fixture.Mint();
        mintRun.ShouldNotLeakSecrets();

        // Assert
        fixture.Server.PasswordOf("metrics").ShouldBe(MetricsTokenFixture.GeneratedPassword);
    }

    [Theory]
    [InlineData("missing-directory")]
    [InlineData("empty")]
    public async Task An_unusable_output_location_is_refused_with_the_exact_verdict(string kind)
    {
        // Arrange
        using var fixture = new MetricsTokenFixture();

        // Act
        var result = await fixture.Mint(output: fixture.InDirectory(kind == "empty" ? string.Empty : "missing/metrics.token"));

        // Assert
        result.ShouldNotLeakSecrets();
        result.Error.ShouldBe("Supply a new output file in an existing directory; an existing file is never replaced.\n");
        result.Output.ShouldBe(string.Empty);
    }

    [Fact]
    public async Task An_output_that_is_an_existing_directory_is_refused_before_the_server_is_contacted()
    {
        // Arrange
        using var fixture = new MetricsTokenFixture();

        // Act
        var result = await fixture.Mint(output: fixture.InDirectory("."));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(2);
        result.Error.ShouldBe("Supply a new output file in an existing directory; an existing file is never replaced.\n");
        fixture.Server.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_missing_administrator_credential_is_named_exactly()
    {
        // Arrange
        using var fixture = new MetricsTokenFixture();

        // Act
        var result = await fixture.Mint(password: null);

        // Assert
        result.ShouldNotLeakSecrets();
        result.Error.ShouldBe("A site credential is missing.\n");
        fixture.Server.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_user_that_already_exists_is_named_in_the_exact_verdict()
    {
        // Arrange
        using var fixture = new MetricsTokenFixture();
        fixture.Server.Users.Add("metrics");

        // Act
        var result = await fixture.Mint();

        // Assert
        result.ShouldNotLeakSecrets();
        result.Error.ShouldBe("REFUSED User 'metrics' exists and its password was never kept. Delete it in the administration console and run again.\n");
    }

    [Fact]
    public async Task A_missing_token_reference_is_reported_before_the_server_is_contacted_with_the_exact_verdict()
    {
        // Arrange
        using var fixture = new MetricsTokenFixture();

        // Act
        var result = await fixture.Verify(null);

        // Assert
        result.ShouldNotLeakSecrets();
        result.Error.ShouldBe("MISSING The token environment reference is unset or empty.\n");
        fixture.Server.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task An_unrecognised_answer_while_verifying_is_reported_as_unmeasured()
    {
        // Arrange
        using var fixture = new MetricsTokenFixture();
        fixture.Server.Overrides["dashboard/metrics/text"] = (HttpStatusCode.OK, "<html>");

        // Act
        var result = await fixture.Verify("fixture-unknown");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldBeRefusedWithoutStandardOutput();
        result.Error.ShouldNotBeEmpty();
    }

    [Theory]
    [InlineData("verify")]
    [InlineData("mint")]
    public async Task The_site_option_is_required(string command)
    {
        // Arrange
        using var fixture = new MetricsTokenFixture();

        // Act
        var result = await fixture.Raw(command, "--output", fixture.InDirectory("x.token"));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldNotBe(0);
        result.Error.ShouldContain("--site", StringComparison.Ordinal);
        fixture.Server.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_mint_without_a_destination_is_refused()
    {
        // Arrange
        using var fixture = new MetricsTokenFixture();

        // Act
        var result = await fixture.MintWith();

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldFail(2, "Give --output, --store or both.");
    }

    [Fact]
    public async Task Help_documents_both_commands_and_every_option()
    {
        // Arrange
        using var fixture = new MetricsTokenFixture();

        var verify = await fixture.Raw("verify", "--help");
        verify.ShouldNotLeakSecrets();

        // Act
        var mint = await fixture.Raw("mint", "--help");

        // Assert
        mint.ShouldNotLeakSecrets();
        verify.Output.ShouldContain("Require that the token reads metrics and is refused Settings and Administration.", StringComparison.Ordinal);
        verify.Output.ShouldContain("Private versioned metrics token declaration.", StringComparison.Ordinal);
        verify.Output.ShouldContain("Environment variable holding the token to verify.", StringComparison.Ordinal);
        mint.Output.ShouldContain("Create the dedicated user and token, prove it is view-only and write it to the output file or the store.", StringComparison.Ordinal);
        mint.Output.ShouldContain("Private versioned metrics token declaration.", StringComparison.Ordinal);
        mint.Output.ShouldContain("New owner-only file that receives the token. An existing file is never replaced. Give this, --store or both.", StringComparison.Ordinal);
    }
}
