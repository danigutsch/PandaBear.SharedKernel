namespace SharedKernel.Convergence.Tests.Unit;

/// <summary>Tests that a step needing a failed or blocked step is skipped while independent steps still run.</summary>
public sealed class DependencyTests
{
    [Fact]
    public async Task By_default_a_step_needs_the_step_before_it_so_a_failure_blocks_everything_after()
    {
        // Arrange
        var observed = new List<string>();
        var run = new ConvergenceRun([DependencySamples.Failing("a"), DependencySamples.Counting("b", observed), DependencySamples.Counting("c", observed)]);

        // Act
        var report = await run.Run(apply: true, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        observed.ShouldBeEmpty();
        report.Steps.Select(static step => step.Name).ToArray().ShouldBe(["a", "b", "c"]);
        report.Steps[1].Observed.Kind.ShouldBe(ObservationKind.Blocked);
        report.Steps[2].Observed.Kind.ShouldBe(ObservationKind.Blocked);
        report.IsComplete.ShouldBeFalse();
        report.IsBlocked.ShouldBeTrue();
    }

    [Fact]
    public async Task An_independent_step_still_runs_after_an_earlier_failure()
    {
        // Arrange
        var observed = new List<string>();
        var run = new ConvergenceRun([DependencySamples.Failing("a"), DependencySamples.Counting("b", observed, requires: [])]);

        // Act
        var report = await run.Run(apply: true, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        observed.ShouldBe(["b"]);
        report.Steps[1].Observed.Kind.ShouldBe(ObservationKind.Satisfied);
        report.IsComplete.ShouldBeFalse();
    }

    [Fact]
    public async Task A_dependent_step_is_reported_blocked_and_names_the_requirement()
    {
        // Arrange
        var observed = new List<string>();
        var run = new ConvergenceRun([DependencySamples.Failing("files"), DependencySamples.Counting("config", observed, requires: ["files"])]);

        // Act
        var report = await run.Run(apply: true, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        var step = report.Steps[1];
        step.Observed.Kind.ShouldBe(ObservationKind.Blocked);
        step.Observed.Reason!.Contains("'files'", StringComparison.Ordinal).ShouldBeTrue();
        step.Executions.ShouldBeEmpty();
        step.Remaining.ShouldBeNull();
    }

    [Fact]
    public async Task A_step_needing_a_blocked_dependent_is_blocked_too_and_names_its_own_requirement()
    {
        // Arrange
        var observed = new List<string>();
        var run = new ConvergenceRun([DependencySamples.Failing("a"), DependencySamples.Counting("b", observed, requires: ["a"]), DependencySamples.Counting("c", observed, requires: ["b"])]);

        // Act
        var report = await run.Run(apply: true, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        observed.ShouldBeEmpty();
        report.Steps[2].Observed.Reason!.Contains("'b'", StringComparison.Ordinal).ShouldBeTrue();
    }

    [Fact]
    public async Task A_step_that_is_itself_blocked_blocks_its_dependents_and_a_preview_goes_on_to_independent_steps()
    {
        // Arrange
        var observed = new List<string>();
        var blocked = new DeclaredStep("volume", _ => Task.FromResult(StepObservation.Blocked("no incus")), requires: []);
        var run = new ConvergenceRun([blocked, DependencySamples.Counting("proxy", observed), DependencySamples.Counting("other", observed, requires: [])]);

        // Act
        var report = await run.Run(cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        observed.ShouldBe(["other"]);
        report.Steps.Select(static step => step.Observed.Kind).ToArray()
            .ShouldBe([ObservationKind.Blocked, ObservationKind.Blocked, ObservationKind.Satisfied]);
        report.IsBlocked.ShouldBeTrue();
        report.IsComplete.ShouldBeFalse();
    }

    [Fact]
    public async Task A_preview_does_not_block_a_step_merely_because_the_step_before_it_has_pending_changes()
    {
        // Arrange
        var observed = new List<string>();
        var log = new List<string>();
        var run = new ConvergenceRun([ConvergenceSamples.StepWithChanges("a", log, "write"), DependencySamples.Counting("b", observed)]);

        // Act
        var report = await run.Run(cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        observed.ShouldBe(["b"]);
        report.PlannedCount.ShouldBe(1);
        report.IsComplete.ShouldBeFalse();
    }

    [Fact]
    public void A_requirement_that_names_a_later_or_unknown_step_is_rejected()
    {
        // Arrange
        var observed = new List<string>();

        // Act
        var errors = new[]
        {
            Record.Exception(() => new ConvergenceRun([DependencySamples.Counting("a", observed, requires: ["b"]), DependencySamples.Counting("b", observed)])),
            Record.Exception(() => new ConvergenceRun([DependencySamples.Counting("a", observed), DependencySamples.Counting("b", observed, requires: ["nope"])])),
            Record.Exception(() => new ConvergenceRun([DependencySamples.Counting("a", observed, requires: ["a"])])),
            Record.Exception(() => new ConvergenceRun([DependencySamples.Counting("a", observed), DependencySamples.Counting("b", observed, requires: [" "])])),
        };

        // Assert
        errors.All(static error => error is ArgumentException).ShouldBeTrue();
    }

    [Fact]
    public async Task By_default_a_failed_change_stops_the_changes_after_it()
    {
        // Arrange
        var run = new ConvergenceRun([DependencySamples.Failing("a")]);

        // Act
        var report = await run.Run(apply: true, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        report.Steps[0].Executions.ShouldHaveSingleItem().Outcome.ShouldBe(ChangeOutcome.Failed);
    }

    [Fact]
    public async Task Independent_changes_carry_on_after_a_failed_change_and_the_failure_is_still_reported()
    {
        // Arrange
        var run = new ConvergenceRun([DependencySamples.Failing("a", independentChanges: true)]);

        // Act
        var report = await run.Run(apply: true, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        report.Steps[0].Executions.Select(static execution => execution.Outcome).ToArray()
            .ShouldBe([ChangeOutcome.Failed, ChangeOutcome.Applied]);
        report.Steps[0].Remaining.ShouldNotBeNull();
        report.IsComplete.ShouldBeFalse();
    }
}
