namespace SharedKernel.Convergence.Tests.Unit;

/// <summary>Tests the argument checks, the defensive copies and the read-only reports of the convergence types.</summary>
public sealed class ValidationTests
{
    [Fact]
    public void A_null_step_list_is_rejected()
    {
        // Arrange
        var construct = () => new ConvergenceRun(null!);

        // Act and Assert
        construct.ShouldThrow<ArgumentNullException>();
    }

    [Fact]
    public void A_null_step_in_the_list_is_rejected()
    {
        // Arrange
        var construct = () => new ConvergenceRun([null!]);

        // Act and Assert
        construct.ShouldThrow<ArgumentException>();
    }

    [Fact]
    public void A_step_with_a_blank_name_is_rejected()
    {
        // Arrange
        var blank = new BlankNamedStep();
        var construct = () => new ConvergenceRun([blank]);

        // Act and Assert
        construct.ShouldThrow<ArgumentException>();
    }

    [Fact]
    public async Task A_run_captures_each_step_name_once()
    {
        // Arrange
        var run = new ConvergenceRun([new RenamingStep()]);

        // Act
        var report = await run.Run(cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        report.Steps[0].Name.ShouldBe("step-0");
    }

    [Fact]
    public async Task A_step_that_returns_no_observation_is_reported_as_a_contract_violation()
    {
        // Arrange
        var step = ConvergenceStep.From("files", _ => Task.FromResult<StepObservation>(null!));
        var run = new ConvergenceRun([step]);

        // Act
        var thrown = await ShouldAssertionExtensions.ShouldThrow<InvalidOperationException>((Func<Task>)(async () =>
            await run.Run(cancellationToken: TestContext.Current.CancellationToken)));

        // Assert
        thrown.Message.Contains("files", StringComparison.Ordinal).ShouldBeTrue();
    }

    [Fact]
    public void A_step_needs_a_name_and_an_observation()
    {
        // Arrange
        var blank = () => ConvergenceStep.From(" ", _ => Task.FromResult(StepObservation.Satisfied()));
        var missing = () => ConvergenceStep.From("files", null!);

        // Act and Assert
        blank.ShouldThrow<ArgumentException>();
        missing.ShouldThrow<ArgumentNullException>();
    }

    [Fact]
    public void A_blocked_observation_rejects_a_blank_reason()
    {
        // Arrange
        var blank = () => StepObservation.Blocked(" ");

        // Act and Assert
        blank.ShouldThrow<ArgumentException>();
    }

    [Fact]
    public void An_observation_of_changes_rejects_a_null_element_and_a_null_list()
    {
        // Arrange
        var nullElement = () => StepObservation.Changes([null!]);
        var nullList = () => StepObservation.Changes(null!);

        // Act and Assert
        nullElement.ShouldThrow<ArgumentException>();
        nullList.ShouldThrow<ArgumentNullException>();
    }

    [Fact]
    public async Task The_run_keeps_its_own_copy_of_the_step_list()
    {
        // Arrange
        var steps = new List<IConvergenceStep> { ConvergenceStep.From("files", _ => Task.FromResult(StepObservation.Satisfied())) };
        var run = new ConvergenceRun(steps);
        steps.Clear();

        // Act
        var report = await run.Run(cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        report.Steps.Count.ShouldBe(1);
    }

    [Fact]
    public void An_observation_keeps_its_own_read_only_copy_of_the_changes()
    {
        // Arrange
        var change = ConvergenceSamples.Change("write a", () => { });
        var source = new List<PlannedChange> { change };
        var observation = StepObservation.Changes(source);
        source.Clear();
        var mutate = () => ((IList<PlannedChange>)observation.PlannedChanges)[0] = ConvergenceSamples.Change("write b", () => { });

        // Act and Assert
        observation.PlannedChanges.Count.ShouldBe(1);
        mutate.ShouldThrow<NotSupportedException>();
    }

    [Fact]
    public async Task The_lists_of_a_report_cannot_be_changed_through_a_down_cast()
    {
        // Arrange
        var log = new List<string>();
        var run = new ConvergenceRun([ConvergenceSamples.StepWithChanges("files", log, "write a")]);
        var report = await run.Run(apply: true, cancellationToken: TestContext.Current.CancellationToken);
        var clearSteps = () => ((IList<StepReport>)report.Steps).Clear();
        var clearExecutions = () => ((IList<ChangeExecution>)report.Steps[0].Executions).Clear();

        // Act and Assert
        clearSteps.ShouldThrow<NotSupportedException>();
        clearExecutions.ShouldThrow<NotSupportedException>();
    }
}
