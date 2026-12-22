namespace SharedKernel.RepoConfig.Tool.Tests.Component;

/// <summary>Exercises <c>verify-retired-signer</c> from the command line.</summary>
[Trait(TestTraitNames.CategoryName, TestTraits.CommandLineCategory)]
public sealed class VerifyRetiredSignerCommandTests
{
    [Theory]
    [InlineData]
    [InlineData("--compromised", "--lost-before", "20010102")]
    [InlineData("--lost-before", "20010230")]
    [InlineData("--lost-before", "2001-01-02")]
    public async Task The_command_requires_exactly_one_valid_rule(params string[] rule)
    {
        // Arrange
        ArgumentNullException.ThrowIfNull(rule);
        using var output = new InvariantStringWriter();
        using var error = new InvariantStringWriter();

        // Act
        var exitCode = await RepoConfigToolRunner.Run(
            ["verify-retired-signer", "--allowed-signers", "/absent/allowed_signers", "--public-key", "/absent/key.pub", .. rule],
            output, error, Path.GetTempPath(), TestContext.Current.CancellationToken);

        // Assert
        exitCode.ShouldBe(1, output.ToString());
        error.ToString().ShouldContain("--lost-before", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("--compromised")]
    [InlineData("--lost-before", "20010102")]
    public async Task The_command_reports_an_input_that_cannot_be_verified(params string[] rule)
    {
        // Arrange
        ArgumentNullException.ThrowIfNull(rule);
        using var output = new InvariantStringWriter();
        using var error = new InvariantStringWriter();

        // Act
        var exitCode = await RepoConfigToolRunner.Run(
            ["verify-retired-signer", "--allowed-signers", "/absent/allowed_signers", "--public-key", "/absent/key.pub", .. rule],
            output, error, Path.GetTempPath(), TestContext.Current.CancellationToken);

        // Assert
        exitCode.ShouldBe(2, output.ToString());
        error.ToString().ShouldContain("Cannot verify the input.", StringComparison.Ordinal);
    }
}
