namespace SharedKernel.Workstation.Tool.Tests.Component;

/// <summary>Tests <c>workstation podman prune</c>.</summary>
[Trait(TestTraitNames.CapabilityName, "WorkstationCommands")]
public sealed class PodmanCommandTests
{
    private const string Section = """ "podmanPrune": { "olderThanHours": 48, "resources": ["container", "image"] } """;

    [Fact]
    public async Task Without_force_nothing_is_removed()
    {
        // Arrange
        using WorkstationHarness harness = new(Section, static _ => new ProcessOutput(0, "true\n"));

        // Act
        var run = await harness.Run("podman", "prune");

        // Assert
        run.ShouldSucceed();
        run.Output.ShouldBe("podman: would prune unused resources older than 48 hours: container, image. Add --force to remove them.\n");
        harness.Commands.ShouldHaveCount(1);
    }

    [Fact]
    public async Task With_force_every_kind_is_pruned()
    {
        // Arrange
        using WorkstationHarness harness = new(Section, static _ => new ProcessOutput(0, "true\n"));

        // Act
        var run = await harness.Run("podman", "prune", "--force");

        // Assert
        run.ShouldSucceed();
        harness.Commands.ShouldHaveCount(3);
    }

    [Theory]
    [InlineData("false", 0, ToolExitCodes.NoResult)]
    [InlineData("true", 125, ToolExitCodes.Failed)]
    public async Task A_refusal_exits_2_and_a_failed_prune_exits_1(string rootless, int pruneExitCode, int exitCode)
    {
        // Arrange
        using WorkstationHarness harness = new(
            Section, run => run.Arguments.Contains("info") ? new ProcessOutput(0, rootless) : new ProcessOutput(pruneExitCode, string.Empty));

        // Act
        var run = await harness.Run("podman", "prune", "--force");

        // Assert
        run.ExitCode.ShouldBe(exitCode);
        run.Error.ShouldStartWith("podman: ", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_missing_section_exits_2()
    {
        // Arrange
        using WorkstationHarness harness = new(string.Empty);

        // Act
        var run = await harness.Run("podman", "prune");

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, ".config/sharedkernel-workstation.json has no podmanPrune section, which this command needs.");
    }
}
