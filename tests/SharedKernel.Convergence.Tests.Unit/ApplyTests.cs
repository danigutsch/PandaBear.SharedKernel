using SharedKernel.Results;

namespace SharedKernel.Convergence.Tests.Unit;

/// <summary>Tests that an apply run applies in order, stops at the first problem and observes again afterwards.</summary>
public sealed class ApplyTests
{
    [Fact]
    public async Task Apply_runs_each_change_in_order_and_observes_the_step_again()
    {
        // Arrange
        var log = new List<string>();
        var step = ConvergenceSamples.StepWithChanges("files", log, "write a", "write b");

        // Act
        var report = await new ConvergenceRun([step]).Run(apply: true, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        log.ShouldBe(["write a", "write b"]);
        report.ApplyRequested.ShouldBeTrue();
        report.PlannedCount.ShouldBe(2);
        report.Steps[0].Executions.Select(static execution => execution.Outcome).ToArray()
            .ShouldBe([ChangeOutcome.Applied, ChangeOutcome.Applied]);
        report.Steps[0].Remaining!.Kind.ShouldBe(ObservationKind.Satisfied);
        report.IsComplete.ShouldBeTrue();
    }

    [Fact]
    public async Task A_completed_apply_reports_complete_with_every_remaining_observation_satisfied()
    {
        // Arrange
        var log = new List<string>();
        var first = ConvergenceSamples.StepWithChanges("packages", log, "install tool");
        var second = ConvergenceSamples.StepWithChanges("config", log, "write config");

        // Act
        var report = await new ConvergenceRun([first, second]).Run(apply: true, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        log.ShouldBe(["install tool", "write config"]);
        report.Steps.Select(static step => step.Remaining!.Kind).ToArray().ShouldBe([ObservationKind.Satisfied, ObservationKind.Satisfied]);
        report.IsComplete.ShouldBeTrue();
        report.IsBlocked.ShouldBeFalse();
    }

    [Fact]
    public async Task A_failed_result_stops_the_run_and_records_its_detail()
    {
        // Arrange
        var secondApplied = false;
        var laterObserved = 0;
        var step = ConvergenceSamples.StepAlwaysPlanning(
            "files",
            ConvergenceSamples.Planned("write a", ChangePrivilege.Unprivileged, () => Result.Conflict("the disk is full")),
            ConvergenceSamples.Planned("write b", ChangePrivilege.Unprivileged, () =>
            {
                secondApplied = true;
                return Result.Ok();
            }));
        var later = ConvergenceStep.From("later", _ =>
        {
            laterObserved++;
            return Task.FromResult(StepObservation.Satisfied());
        });

        // Act
        var report = await new ConvergenceRun([step, later]).Run(apply: true, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        secondApplied.ShouldBeFalse();
        laterObserved.ShouldBe(0);
        var execution = report.Steps[0].Executions.ShouldHaveSingleItem();
        execution.Outcome.ShouldBe(ChangeOutcome.Failed);
        execution.Detail!.Contains("the disk is full", StringComparison.Ordinal).ShouldBeTrue();
        report.Steps[0].Remaining.ShouldBeNull();
        report.IsComplete.ShouldBeFalse();
    }

    [Fact]
    public async Task A_thrown_exception_is_recorded_as_a_failure_and_later_changes_do_not_run()
    {
        // Arrange
        var secondApplied = false;
        var step = ConvergenceSamples.StepAlwaysPlanning(
            "files",
            ConvergenceSamples.Planned("write a", ChangePrivilege.Unprivileged, () => throw new InvalidOperationException("boom")),
            ConvergenceSamples.Planned("write b", ChangePrivilege.Unprivileged, () =>
            {
                secondApplied = true;
                return Result.Ok();
            }));

        // Act
        var report = await new ConvergenceRun([step]).Run(apply: true, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        secondApplied.ShouldBeFalse();
        var execution = report.Steps[0].Executions.ShouldHaveSingleItem();
        execution.Outcome.ShouldBe(ChangeOutcome.Failed);
        execution.Detail.ShouldBe("InvalidOperationException: boom");
        report.IsComplete.ShouldBeFalse();
    }

    [Fact]
    public async Task An_unsupported_change_is_recorded_and_stops_the_run()
    {
        // Arrange
        var applied = false;
        var step = ConvergenceSamples.StepAlwaysPlanning(
            "files",
            ConvergenceSamples.Planned("write a", ChangePrivilege.Unsupported, () =>
            {
                applied = true;
                return Result.Ok();
            }));

        // Act
        var report = await new ConvergenceRun([step]).Run(apply: true, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        applied.ShouldBeFalse();
        report.Steps[0].Executions.ShouldHaveSingleItem().Outcome.ShouldBe(ChangeOutcome.Unsupported);
        report.IsComplete.ShouldBeFalse();
    }

    [Fact]
    public async Task An_elevated_change_runs_only_when_the_authorizer_approves_that_step_and_change()
    {
        // Arrange
        var applied = 0;
        var asked = new List<string>();
        var change = ConvergenceSamples.Planned("install tool", ChangePrivilege.Elevated, () =>
        {
            applied++;
            return Result.Ok();
        });
        var step = ConvergenceStep.From("packages", _ => Task.FromResult(applied == 0 ? StepObservation.Changes([change]) : StepObservation.Satisfied()));

        // Act
        var report = await new ConvergenceRun([step]).Run(
            apply: true,
            authorizeElevation: (stepName, planned) =>
            {
                asked.Add($"{stepName}: {planned.Description}");
                return true;
            },
            cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        asked.ShouldBe(["packages: install tool"]);
        applied.ShouldBe(1);
        report.Steps[0].Executions.ShouldHaveSingleItem().Outcome.ShouldBe(ChangeOutcome.Applied);
        report.IsComplete.ShouldBeTrue();
    }

    [Fact]
    public async Task Without_an_authorizer_an_elevated_change_is_denied()
    {
        // Arrange
        var applied = false;
        var step = ConvergenceSamples.StepAlwaysPlanning(
            "packages",
            ConvergenceSamples.Planned("install tool", ChangePrivilege.Elevated, () =>
            {
                applied = true;
                return Result.Ok();
            }));

        // Act
        var withoutAuthorizer = await new ConvergenceRun([step]).Run(apply: true, cancellationToken: TestContext.Current.CancellationToken);
        var refusing = await new ConvergenceRun([step]).Run(apply: true, authorizeElevation: static (_, _) => false, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        applied.ShouldBeFalse();
        withoutAuthorizer.Steps[0].Executions.ShouldHaveSingleItem().Outcome.ShouldBe(ChangeOutcome.ElevationDenied);
        refusing.Steps[0].Executions.ShouldHaveSingleItem().Outcome.ShouldBe(ChangeOutcome.ElevationDenied);
        withoutAuthorizer.IsComplete.ShouldBeFalse();
    }

    [Fact]
    public async Task A_step_that_is_blocked_during_apply_stops_the_run_incomplete()
    {
        // Arrange
        var laterObserved = 0;
        var satisfied = ConvergenceStep.From("packages", _ => Task.FromResult(StepObservation.Satisfied()));
        var blocked = ConvergenceStep.From("volume", _ => Task.FromResult(StepObservation.Blocked("the volume group is missing")));
        var later = ConvergenceStep.From("later", _ =>
        {
            laterObserved++;
            return Task.FromResult(StepObservation.Satisfied());
        });

        // Act
        var report = await new ConvergenceRun([satisfied, blocked, later]).Run(apply: true, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        laterObserved.ShouldBe(0);
        report.IsBlocked.ShouldBeTrue();
        report.IsComplete.ShouldBeFalse();
        report.Steps.Select(static step => step.Name).ToArray().ShouldBe(["packages", "volume", "later"]);
    }

    [Fact]
    public async Task An_apply_that_leaves_the_step_unsatisfied_is_incomplete_and_is_not_retried()
    {
        // Arrange
        var applied = 0;
        var laterObserved = 0;
        var step = ConvergenceSamples.StepAlwaysPlanning(
            "files",
            ConvergenceSamples.Planned("write a", ChangePrivilege.Unprivileged, () =>
            {
                applied++;
                return Result.Ok();
            }));
        var later = ConvergenceStep.From("later", _ =>
        {
            laterObserved++;
            return Task.FromResult(StepObservation.Satisfied());
        });

        // Act
        var report = await new ConvergenceRun([step, later]).Run(apply: true, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        applied.ShouldBe(1);
        laterObserved.ShouldBe(0);
        report.Steps[0].Executions.ShouldHaveSingleItem().Outcome.ShouldBe(ChangeOutcome.Applied);
        report.Steps[0].Remaining!.Kind.ShouldBe(ObservationKind.Changes);
        report.IsComplete.ShouldBeFalse();
    }

    [Fact]
    public async Task Cancellation_before_a_change_propagates_and_the_change_does_not_run()
    {
        // Arrange
        using var source = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var secondApplied = false;
        var step = ConvergenceSamples.StepAlwaysPlanning(
            "files",
            ConvergenceSamples.Planned("write a", ChangePrivilege.Unprivileged, () =>
            {
                source.Cancel();
                return Result.Ok();
            }),
            ConvergenceSamples.Planned("write b", ChangePrivilege.Unprivileged, () =>
            {
                secondApplied = true;
                return Result.Ok();
            }));
        var run = new ConvergenceRun([step]);

        // Act
        var thrown = await ShouldAssertionExtensions.ShouldThrowAssignableTo<OperationCanceledException>((Func<Task>)(async () =>
            await run.Run(apply: true, cancellationToken: source.Token)));

        // Assert
        thrown.CancellationToken.ShouldBe(source.Token);
        secondApplied.ShouldBeFalse();
    }

    [Fact]
    public async Task A_failed_result_keeps_its_error_code_and_validation_messages()
    {
        // Arrange
        var step = ConvergenceSamples.StepAlwaysPlanning(
            "files",
            ConvergenceSamples.Planned("write a", ChangePrivilege.Unprivileged, () => Result.Invalid("The path is invalid.", "path", "must be absolute")));

        // Act
        var report = await new ConvergenceRun([step]).Run(apply: true, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        var detail = report.Steps[0].Executions.ShouldHaveSingleItem().Detail!;
        detail.Contains("The path is invalid.", StringComparison.Ordinal).ShouldBeTrue();
        detail.Contains("path", StringComparison.Ordinal).ShouldBeTrue();
        detail.Contains("must be absolute", StringComparison.Ordinal).ShouldBeTrue();
    }

    [Fact]
    public async Task A_failed_result_without_error_details_still_gets_a_detail()
    {
        // Arrange
        var step = ConvergenceSamples.StepAlwaysPlanning(
            "files",
            ConvergenceSamples.Planned("write a", ChangePrivilege.Unprivileged, () => default));

        // Act
        var report = await new ConvergenceRun([step]).Run(apply: true, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        var execution = report.Steps[0].Executions.ShouldHaveSingleItem();
        execution.Outcome.ShouldBe(ChangeOutcome.Failed);
        string.IsNullOrWhiteSpace(execution.Detail).ShouldBeFalse();
    }

    [Fact]
    public async Task An_exception_thrown_while_the_run_is_being_cancelled_is_still_recorded_as_a_failure()
    {
        // Arrange
        using var source = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var step = ConvergenceSamples.StepAlwaysPlanning(
            "files",
            ConvergenceSamples.Planned("write a", ChangePrivilege.Unprivileged, () =>
            {
                source.Cancel();
                throw new IOException("the child process was killed");
            }));

        // Act
        var report = await new ConvergenceRun([step]).Run(apply: true, cancellationToken: source.Token);

        // Assert
        var execution = report.Steps[0].Executions.ShouldHaveSingleItem();
        execution.Outcome.ShouldBe(ChangeOutcome.Failed);
        execution.Detail.ShouldBe("IOException: the child process was killed");
    }

    [Fact]
    public async Task A_cancellation_exception_from_the_run_token_propagates_from_a_change()
    {
        // Arrange
        using var source = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var step = ConvergenceSamples.StepAlwaysPlanning(
            "files",
            ConvergenceSamples.Planned("write a", ChangePrivilege.Unprivileged, () =>
            {
                source.Cancel();
                throw new OperationCanceledException(source.Token);
            }));
        var run = new ConvergenceRun([step]);

        // Act
        var thrown = await ShouldAssertionExtensions.ShouldThrowAssignableTo<OperationCanceledException>((Func<Task>)(async () =>
            await run.Run(apply: true, cancellationToken: source.Token)));

        // Assert
        thrown.CancellationToken.ShouldBe(source.Token);
    }

    [Fact]
    public async Task A_cancellation_exception_that_the_run_token_did_not_cause_is_recorded_as_a_failure()
    {
        // Arrange
        var step = ConvergenceSamples.StepAlwaysPlanning(
            "files",
            ConvergenceSamples.Planned("write a", ChangePrivilege.Unprivileged, () => throw new OperationCanceledException("the inner timeout elapsed")));

        // Act
        var report = await new ConvergenceRun([step]).Run(apply: true, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        var execution = report.Steps[0].Executions.ShouldHaveSingleItem();
        execution.Outcome.ShouldBe(ChangeOutcome.Failed);
        execution.Detail.ShouldBe("OperationCanceledException: the inner timeout elapsed");
    }

    [Fact]
    public async Task An_unsupported_change_stops_later_steps()
    {
        // Arrange
        var laterObserved = 0;
        var step = ConvergenceSamples.StepAlwaysPlanning("files", ConvergenceSamples.Planned("write a", ChangePrivilege.Unsupported, () => Result.Ok()));
        var later = ConvergenceStep.From("later", _ =>
        {
            laterObserved++;
            return Task.FromResult(StepObservation.Satisfied());
        });

        // Act
        var report = await new ConvergenceRun([step, later]).Run(apply: true, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        laterObserved.ShouldBe(0);
        report.Steps.Select(static step => step.Observed.Kind).ToArray().ShouldBe([ObservationKind.Changes, ObservationKind.Blocked]);
    }

    [Fact]
    public async Task A_denied_elevation_stops_later_steps_and_later_changes()
    {
        // Arrange
        var laterObserved = 0;
        var secondApplied = false;
        var step = ConvergenceSamples.StepAlwaysPlanning(
            "packages",
            ConvergenceSamples.Planned("install tool", ChangePrivilege.Elevated, () => Result.Ok()),
            ConvergenceSamples.Planned("write config", ChangePrivilege.Unprivileged, () =>
            {
                secondApplied = true;
                return Result.Ok();
            }));
        var later = ConvergenceStep.From("later", _ =>
        {
            laterObserved++;
            return Task.FromResult(StepObservation.Satisfied());
        });

        // Act
        var report = await new ConvergenceRun([step, later]).Run(apply: true, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        secondApplied.ShouldBeFalse();
        laterObserved.ShouldBe(0);
        report.Steps[0].Executions.Count.ShouldBe(1);
    }

    [Fact]
    public async Task A_step_that_becomes_blocked_after_its_changes_is_reported_blocked_and_stops_the_run()
    {
        // Arrange
        var observations = 0;
        var laterObserved = 0;
        var step = ConvergenceStep.From("tools", _ => Task.FromResult(++observations == 1
            ? StepObservation.Changes([ConvergenceSamples.Change("install tool", () => { })])
            : StepObservation.Blocked("the tool needs a restart")));
        var later = ConvergenceStep.From("later", _ =>
        {
            laterObserved++;
            return Task.FromResult(StepObservation.Satisfied());
        });

        // Act
        var report = await new ConvergenceRun([step, later]).Run(apply: true, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        laterObserved.ShouldBe(0);
        report.IsBlocked.ShouldBeTrue();
        report.IsComplete.ShouldBeFalse();
        report.Steps[0].Remaining!.Reason.ShouldBe("the tool needs a restart");
    }

    [Fact]
    public async Task A_preview_never_asks_the_elevation_authorizer()
    {
        // Arrange
        var asked = 0;
        var step = ConvergenceSamples.StepAlwaysPlanning("packages", ConvergenceSamples.Planned("install tool", ChangePrivilege.Elevated, () => Result.Ok()));

        // Act
        await new ConvergenceRun([step]).Run(
            authorizeElevation: (_, _) =>
            {
                asked++;
                return true;
            },
            cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        asked.ShouldBe(0);
    }

    [Fact]
    public async Task An_apply_observes_a_step_with_changes_exactly_twice_and_a_satisfied_step_once()
    {
        // Arrange
        var changed = 0;
        var satisfied = 0;
        var applied = false;
        var withChanges = ConvergenceStep.From("files", _ =>
        {
            changed++;
            return Task.FromResult(applied
                ? StepObservation.Satisfied()
                : StepObservation.Changes([ConvergenceSamples.Change("write a", () => applied = true)]));
        });
        var alreadyDone = ConvergenceStep.From("config", _ =>
        {
            satisfied++;
            return Task.FromResult(StepObservation.Satisfied());
        });

        // Act
        await new ConvergenceRun([withChanges, alreadyDone]).Run(apply: true, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        changed.ShouldBe(2);
        satisfied.ShouldBe(1);
    }
}
