namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Pins the exact words of the second-factor reset, which an operator reads before and after a deletion.</summary>
public sealed class AuthentikMfaResetWordingTests
{
    [Fact]
    public async Task An_acknowledged_reset_says_it_is_applying_and_does_not_claim_a_dry_run()
    {
        // Arrange
        using var f = AuthentikPeopleFixture.Converged();
        f.Server.AddDevice("totp", "alice", "phone");

        // Act
        var result = await f.Run("mfa-reset", extra: ["--person", "alice", "--ack"]);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(0, result.Output);
        result.Output.ShouldContain("APPLY alice: deleting 1 device(s)\n", StringComparison.Ordinal);
        result.Output.ShouldNotContain("DRY-RUN", StringComparison.Ordinal);
        result.Output.ShouldNotContain("WOULD delete", StringComparison.Ordinal);
        result.Output.ShouldNotContain("Nothing was changed", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_dry_run_over_a_device_that_is_not_a_paper_code_device_does_not_warn_about_paper_codes()
    {
        // Arrange
        using var f = AuthentikPeopleFixture.Converged();
        f.Server.AddDevice("totp", "alice", "phone");

        // Act
        var result = await f.Run("mfa-reset", extra: ["--person", "alice"]);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(0, result.Output);
        result.Output.ShouldContain("DRY-RUN alice: WOULD delete 1 device(s)\n", StringComparison.Ordinal);
        result.Output.ShouldNotContain("paper-code", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_dry_run_over_only_a_paper_code_device_warns_that_spent_codes_must_not_be_issued_again()
    {
        // Arrange
        using var f = AuthentikPeopleFixture.Converged();
        f.Server.AddDevice("static", "alice", "paper-codes", codes: [FakePeopleAuthentik.Code]);

        // Act
        var result = await f.Run("mfa-reset", extra: ["--person", "alice"]);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(0, result.Output);
        result.Output.ShouldContain("WARN alice: this also deletes their paper-code device. Codes already spent must not be issued again: rotate the paper codes before re-issuing a set.\n", StringComparison.Ordinal);
    }
}
