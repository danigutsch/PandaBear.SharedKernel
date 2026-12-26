namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>Tests what <see cref="PodmanPrune"/> removes and when it refuses.</summary>
[Trait(TestTraitNames.CapabilityName, "PodmanPrune")]
public sealed class PodmanPruneTests
{
    private static readonly PodmanPruneDeclaration Declaration = new(48, ["container", "volume"]);
    private static readonly ProcessOutput Rootless = new(0, "true\n");
    private static readonly ProcessOutput Success = new(0, string.Empty);

    [Fact]
    public async Task Without_removal_only_the_engine_is_checked()
    {
        // Arrange
        var runner = ScriptedProcessRunner.InOrder(Rootless);
        using InvariantStringWriter output = new();

        // Act
        var report = await new PodmanPrune(Declaration, runner).Run(remove: false, output, TestContext.Current.CancellationToken);

        // Assert
        report.Outcome.ShouldBe(PodmanPruneOutcome.Previewed);
        var run = runner.Runs.ShouldHaveSingleItem();
        run.FileName.ShouldBe("/usr/bin/podman");
        run.Arguments.ShouldBe(["--remote=false", "info", "--format", "{{.Host.Security.Rootless}}"]);
    }

    [Fact]
    public async Task Every_declared_kind_is_pruned_in_order_with_the_age_filter()
    {
        // Arrange
        var runner = ScriptedProcessRunner.InOrder(Rootless, Success, Success);
        using InvariantStringWriter output = new();

        // Act
        var report = await new PodmanPrune(Declaration, runner).Run(remove: true, output, TestContext.Current.CancellationToken);

        // Assert
        report.Outcome.ShouldBe(PodmanPruneOutcome.Pruned, report.Detail ?? string.Empty);
        runner.Runs.Skip(1).Select(static run => string.Join(' ', run.Arguments)).ShouldBe(
        [
            "--remote=false container prune --force --filter until=48h",
            "--remote=false volume prune --force --filter until=48h",
        ]);
        runner.Runs[1].Forward.ShouldBeSameAs(output);
    }

    [Theory]
    [InlineData(0, "false")]
    [InlineData(0, "")]
    [InlineData(125, "true")]
    public async Task An_engine_that_is_not_certainly_rootless_is_refused(int exitCode, string answer)
    {
        // Arrange
        var runner = ScriptedProcessRunner.InOrder(new ProcessOutput(exitCode, answer));
        using InvariantStringWriter output = new();

        // Act
        var report = await new PodmanPrune(Declaration, runner).Run(remove: true, output, TestContext.Current.CancellationToken);

        // Assert
        report.Outcome.ShouldBe(PodmanPruneOutcome.Refused);
        report.Detail.ShouldNotBeNull();
        runner.Runs.ShouldHaveCount(1);
    }

    [Fact]
    public async Task A_failed_kind_stops_the_later_ones()
    {
        // Arrange
        var runner = ScriptedProcessRunner.InOrder(Rootless, new ProcessOutput(125, string.Empty, "Error: in use"));
        using InvariantStringWriter output = new();

        // Act
        var report = await new PodmanPrune(Declaration, runner).Run(remove: true, output, TestContext.Current.CancellationToken);

        // Assert
        report.Outcome.ShouldBe(PodmanPruneOutcome.Failed);
        report.Detail.ShouldBe("podman container prune failed with exit code 125. Error: in use");
        runner.Runs.ShouldHaveCount(2);
    }

    [Fact]
    public async Task No_run_gets_the_variables_that_select_another_engine()
    {
        // Arrange
        var runner = ScriptedProcessRunner.InOrder(Rootless, Success, Success);
        using InvariantStringWriter output = new();

        // Act
        await new PodmanPrune(Declaration, runner).Run(remove: true, output, TestContext.Current.CancellationToken);

        // Assert
        runner.Runs.ShouldAllSatisfy(static run =>
        {
            run.StartInfo.Environment.ContainsKey("CONTAINER_HOST").ShouldBeFalse();
            run.StartInfo.Environment.ContainsKey("CONTAINER_CONNECTION").ShouldBeFalse();
        });
    }

    [Theory]
    [InlineData(0, "image", "olderThanHours must be from 1 to 87600.")]
    [InlineData(1, "system", "resources[0] must be container, image, network, or volume.")]
    public void An_invalid_declaration_is_refused(int hours, string resource, string message)
    {
        // Arrange
        Action create = () => _ = new PodmanPrune(new PodmanPruneDeclaration(hours, [resource]), ScriptedProcessRunner.InOrder());

        // Act
        var exception = create.ShouldThrow<ArgumentException>();

        // Assert
        exception.Message.ShouldStartWith(message, StringComparison.Ordinal);
    }
}
