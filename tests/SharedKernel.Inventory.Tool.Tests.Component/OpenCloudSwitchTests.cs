using System.Net;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves that impersonation is never left on: every failure of the enable, the mint or the disable ends with the switch put back or loudly reported.</summary>
public sealed class OpenCloudSwitchTests
{
    [Fact]
    public async Task A_failure_of_the_first_enable_step_changes_nothing_and_needs_no_undo()
    {
        // Arrange
        using var fixture = new OpenCloudFixture();
        fixture.Switch.Failures.Add("apply on");

        // Act
        var result = await fixture.Mint("alice");

        // Assert
        result.ExitCode.ShouldBe(1);
        result.Error.ShouldContain("nothing was changed", StringComparison.Ordinal);
        fixture.Switch.Steps.ShouldBe(["apply on"]);
        fixture.Server.Requests.ShouldNotContain(request => request.Method == "POST");
        File.Exists(fixture.InDirectory("minted.token")).ShouldBeFalse();
    }

    [Fact]
    public async Task An_enable_that_stored_the_value_and_then_failed_is_switched_back()
    {
        // Arrange
        using var fixture = new OpenCloudFixture();
        fixture.Switch.Failures.Add("restart on");

        // Act
        var result = await fixture.Mint("alice");

        // Assert
        result.ExitCode.ShouldBe(1);
        result.Error.ShouldContain("The switch was put back", StringComparison.Ordinal);
        result.Error.ShouldNotContain("STILL ON", StringComparison.Ordinal);
        fixture.Switch.Steps.ShouldBe(["apply on", "restart", "apply off", "restart"]);
        fixture.Server.Requests.ShouldNotContain(request => request.Method == "POST");
        fixture.Server.Impersonation.ShouldBeFalse();
    }

    [Fact]
    public async Task An_enable_that_landed_and_cannot_be_switched_back_says_so_loudly_and_names_the_repair()
    {
        // Arrange
        using var fixture = new OpenCloudFixture();
        fixture.Switch.Failures.Add("restart on");
        fixture.Switch.Failures.Add("apply off");

        // Act
        var result = await fixture.Mint("alice");

        // Assert
        result.ExitCode.ShouldBe(1);
        result.Error.ShouldContain("IMPERSONATION IS STILL ON", StringComparison.Ordinal);
        result.Error.ShouldContain("switchctl apply off", StringComparison.Ordinal);
        result.Error.ShouldContain("switchctl restart", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_command_that_cannot_start_counts_as_a_failed_step()
    {
        // Arrange
        using var fixture = new OpenCloudFixture();
        fixture.Switch.Crashes.Add("restart on");

        // Act
        var result = await fixture.Mint("alice");

        // Assert
        result.ExitCode.ShouldBe(1);
        result.Error.ShouldContain("The switch was put back", StringComparison.Ordinal);
        result.Error.ShouldNotContain("private start failure", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(HttpStatusCode.InternalServerError, "answered 500")]
    [InlineData(HttpStatusCode.Forbidden, "answered 403")]
    public async Task A_refused_mint_still_turns_impersonation_back_off_and_keeps_nothing(HttpStatusCode status, string reason)
    {
        // Arrange
        using var fixture = new OpenCloudFixture();
        fixture.Server.Overrides["POST /auth-app/tokens"] = (status, "private body");

        // Act
        var result = await fixture.Mint("alice");

        // Assert
        result.ExitCode.ShouldBe(1);
        result.Error.ShouldContain(reason, StringComparison.Ordinal);
        result.Error.ShouldNotContain("private body", StringComparison.Ordinal);
        fixture.Switch.Steps.ShouldBe(["apply on", "restart", "apply off", "restart"]);
        File.Exists(fixture.InDirectory("minted.token")).ShouldBeFalse();
    }

    [Fact]
    public async Task A_lost_connection_during_the_mint_still_turns_impersonation_back_off()
    {
        // Arrange
        using var fixture = new OpenCloudFixture();
        fixture.Server.Faults.Add("POST /auth-app/tokens");

        // Act
        var result = await fixture.Mint("alice");

        // Assert
        result.ExitCode.ShouldBe(1);
        result.Error.ShouldContain("did not give an answer", StringComparison.Ordinal);
        fixture.Switch.Steps.ShouldBe(["apply on", "restart", "apply off", "restart"]);
        fixture.Server.Impersonation.ShouldBeFalse();
    }

    [Theory]
    [InlineData("""{"label":"no token here"}""", "no token")]
    [InlineData("""{"token":""}""", "no token")]
    [InlineData("""{"data":{"token":"secret-in-a-body"}}""", "no token")]
    [InlineData("""["secret-in-a-body"]""", "no JSON object")]
    [InlineData("secret-in-a-body", "no JSON")]
    public async Task A_response_of_the_wrong_shape_is_described_without_quoting_it(string body, string reason)
    {
        // Arrange
        using var fixture = new OpenCloudFixture();
        fixture.Server.Overrides["POST /auth-app/tokens"] = (HttpStatusCode.OK, body);

        // Act
        var result = await fixture.Mint("alice");

        // Assert
        result.ExitCode.ShouldBe(1);
        result.Error.ShouldContain(reason, StringComparison.Ordinal);
        result.Error.ShouldNotContain("secret-in-a-body", StringComparison.Ordinal);
        fixture.Switch.Steps.ShouldBe(["apply on", "restart", "apply off", "restart"]);
        File.Exists(fixture.InDirectory("minted.token")).ShouldBeFalse();
    }

    [Fact]
    public async Task A_mint_that_succeeded_but_could_not_switch_back_keeps_no_token_and_says_so_loudly()
    {
        // Arrange
        using var fixture = new OpenCloudFixture();
        fixture.Switch.Failures.Add("apply off");

        // Act
        var result = await fixture.Mint("alice");

        // Assert
        result.ExitCode.ShouldBe(1);
        result.Error.ShouldContain("IMPERSONATION IS STILL ON", StringComparison.Ordinal);
        File.Exists(fixture.InDirectory("minted.token")).ShouldBeFalse();
        fixture.Server.Impersonation.ShouldBeTrue();
    }
}
