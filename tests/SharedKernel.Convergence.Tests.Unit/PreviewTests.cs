using SharedKernel.Results;

namespace SharedKernel.Convergence.Tests.Unit;

/// <summary>Tests that a preview observes steps in order, never applies anything and reports what is pending.</summary>
public sealed class PreviewTests
{
    [Fact]
    public async Task A_preview_never_calls_an_apply_delegate()
    {
        // Arrange
        var applied = 0;
        var step = ConvergenceStep.From("files", _ => Task.FromResult(StepObservation.Changes(
        [
            ConvergenceSamples.Change("write a", () => applied++),
            ConvergenceSamples.Change("write b", () => applied++),
        ])));

        // Act
        var report = await new ConvergenceRun([step]).Run(cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        applied.ShouldBe(0);
        report.ApplyRequested.ShouldBeFalse();
        report.PlannedCount.ShouldBe(2);
        report.IsComplete.ShouldBeFalse();
        report.Steps[0].Executions.Count.ShouldBe(0);
        report.Steps[0].Remaining.ShouldBeNull();
    }

    [Fact]
    public async Task A_preview_observes_steps_in_order_and_reports_each_one()
    {
        // Arrange
        var order = new List<string>();
        var first = ConvergenceStep.From("first", async _ => await ConvergenceSamples.Observed(order, "first", StepObservation.Satisfied()));
        var second = ConvergenceStep.From("second", async _ => await ConvergenceSamples.Observed(order, "second", StepObservation.Changes([ConvergenceSamples.Change("change", () => { })])));

        // Act
        var report = await new ConvergenceRun([first, second]).Run(cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        order.ShouldBe(["first", "second"]);
        report.Steps.Select(static step => step.Name).ToArray().ShouldBe(["first", "second"]);
        report.Steps[0].Observed.Kind.ShouldBe(ObservationKind.Satisfied);
        report.Steps[1].Observed.Kind.ShouldBe(ObservationKind.Changes);
        report.PlannedCount.ShouldBe(1);
    }

    [Fact]
    public async Task A_blocked_step_blocks_the_steps_after_it_and_they_are_not_observed()
    {
        // Arrange
        var laterObserved = 0;
        var blocked = ConvergenceStep.From("tools", _ => Task.FromResult(StepObservation.Blocked("the tool is not installed yet")));
        var later = ConvergenceStep.From("later", _ =>
        {
            laterObserved++;
            return Task.FromResult(StepObservation.Satisfied());
        });

        // Act
        var report = await new ConvergenceRun([blocked, later]).Run(cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        laterObserved.ShouldBe(0);
        report.IsBlocked.ShouldBeTrue();
        report.IsComplete.ShouldBeFalse();
        report.Steps.Select(static step => step.Observed.Kind).ToArray().ShouldBe([ObservationKind.Blocked, ObservationKind.Blocked]);
        report.Steps[0].Observed.Reason.ShouldBe("the tool is not installed yet");
    }

    [Fact]
    public async Task Satisfied_steps_give_a_complete_report_with_zero_pending_changes()
    {
        // Arrange
        var step = ConvergenceStep.From("files", _ => Task.FromResult(StepObservation.Satisfied()));

        // Act
        var report = await new ConvergenceRun([step]).Run(cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        report.PlannedCount.ShouldBe(0);
        report.IsBlocked.ShouldBeFalse();
        report.IsComplete.ShouldBeTrue();
    }

    [Fact]
    public async Task An_empty_step_list_gives_a_complete_report()
    {
        // Arrange
        var run = new ConvergenceRun([]);

        // Act
        var report = await run.Run(cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        report.Steps.Count.ShouldBe(0);
        report.PlannedCount.ShouldBe(0);
        report.IsComplete.ShouldBeTrue();
    }

    [Fact]
    public void Two_steps_with_the_same_name_are_rejected()
    {
        // Arrange
        var first = ConvergenceStep.From("files", _ => Task.FromResult(StepObservation.Satisfied()));
        var second = ConvergenceStep.From("files", _ => Task.FromResult(StepObservation.Satisfied()));

        // Act
        var construct = () => new ConvergenceRun([first, second]);

        // Assert
        construct.ShouldThrow<ArgumentException>();
    }

    [Fact]
    public void A_planned_change_rejects_a_blank_description_and_a_null_delegate()
    {
        // Arrange
        var blank = () => new PlannedChange(" ", ChangePrivilege.Unprivileged, _ => Task.FromResult(Result.Ok()));
        var missing = () => new PlannedChange("write", ChangePrivilege.Unprivileged, null!);

        // Act, Assert
        blank.ShouldThrow<ArgumentException>();
        missing.ShouldThrow<ArgumentNullException>();
    }

    [Fact]
    public void A_planned_change_rejects_a_privilege_that_is_not_defined()
    {
        // Arrange
        var undefined = () => new PlannedChange("write", (ChangePrivilege)99, _ => Task.FromResult(Result.Ok()));

        // Act, Assert
        undefined.ShouldThrow<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void An_observation_of_changes_rejects_an_empty_list()
    {
        // Arrange
        var empty = () => StepObservation.Changes([]);

        // Act, Assert
        empty.ShouldThrow<ArgumentException>();
    }
}
