namespace SharedKernel.RepoConfig.Tool.Tests.Component;

/// <summary>Exercises <c>verify-signer-labels</c> from the command line.</summary>
[Trait(TestTraitNames.CategoryName, TestTraits.CommandLineCategory)]
public sealed class VerifySignerLabelsCommandTests
{
    [Theory]
    [InlineData("agents@alpha", 0)]
    [InlineData("alpha", 1)]
    public async Task The_command_reports_the_label_of_each_selected_record(string comment, int exitCode)
    {
        // Arrange
        using var directory = new TemporaryDirectory();
        var path = Path.Join(directory.Path, "allowed_signers");
        await File.WriteAllTextAsync(path, $"agent-a ssh-ed25519 AAAAC3NzaC1lZDI1NTE5AAAAIFIXTURE {comment}\nperson ssh-ed25519 AAAAC3NzaC1lZDI1NTE5AAAAIFIXTURE Person\n",
            TestContext.Current.CancellationToken);
        using var output = new InvariantStringWriter();
        using var error = new InvariantStringWriter();

        // Act
        var result = await RepoConfigToolRunner.Run(
            ["verify-signer-labels", "--file", path, "--pattern", "agents@{name}", "--principal-glob", "agent-*"],
            output, error, directory.Path, TestContext.Current.CancellationToken);

        // Assert
        result.ShouldBe(exitCode, error.ToString());
        var message = exitCode == 0 ? output.ToString() : error.ToString();
        message.ShouldContain(exitCode == 0 ? "Checked 1" : "Line 1:", StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_command_requires_a_file_and_a_pattern()
    {
        // Arrange
        using var output = new InvariantStringWriter();
        using var error = new InvariantStringWriter();

        // Act
        var result = await RepoConfigToolRunner.Run(["verify-signer-labels"], output, error, Path.GetTempPath(), TestContext.Current.CancellationToken);

        // Assert
        result.ShouldBe(1, output.ToString());
        error.ToString().ShouldContain("--pattern", StringComparison.Ordinal);
    }
}
