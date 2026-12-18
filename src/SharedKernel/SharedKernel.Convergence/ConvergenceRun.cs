namespace SharedKernel.Convergence;

/// <summary>Runs ordered steps in preview or apply mode.</summary>
public sealed class ConvergenceRun
{
    private readonly IConvergenceStep[] steps;

    /// <summary>Creates a run over the steps, in the order they are given.</summary>
    /// <param name="steps">The steps. Their names must be unique.</param>
    /// <exception cref="ArgumentNullException"><paramref name="steps"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">Two steps share a name.</exception>
    public ConvergenceRun(IReadOnlyList<IConvergenceStep> steps)
    {
        ArgumentNullException.ThrowIfNull(steps);
        this.steps = [.. steps];
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var step in this.steps)
        {
            if (!names.Add(step.Name))
            {
                throw new ArgumentException($"Two steps are named '{step.Name}'.", nameof(steps));
            }
        }
    }

    /// <summary>Observes the steps in order and, when asked, applies what they plan.</summary>
    /// <remarks>
    /// A preview never calls an apply action. An apply observes a step, applies its changes in order, observes it again and moves on only
    /// when it is satisfied; a failed, unsupported or unauthorized change, a blocked step or a step that is still unsatisfied after its
    /// changes stops the run. Nothing is retried.
    /// </remarks>
    /// <param name="apply">Applies the planned changes.</param>
    /// <param name="authorizeElevation">Approves elevation for a step name and change; without it every elevated change is denied.</param>
    /// <param name="cancellationToken">Cancels the run before the next observation or change.</param>
    /// <returns>What the run saw and did.</returns>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    public async Task<ConvergenceReport> Run(
        bool apply = false, Func<string, PlannedChange, bool>? authorizeElevation = null, CancellationToken cancellationToken = default)
    {
        List<StepReport> reports = [];
        var pending = 0;
        var blocked = false;
        var stopped = false;
        foreach (var step in steps)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var observed = await step.Observe(cancellationToken).ConfigureAwait(false);
            pending += observed.PlannedChanges.Count;
            if (observed.Kind == ObservationKind.Blocked)
            {
                reports.Add(new StepReport(step.Name, observed, [], null));
                blocked = true;
                stopped = true;
                break;
            }

            if (!apply || observed.Kind == ObservationKind.Satisfied)
            {
                reports.Add(new StepReport(step.Name, observed, [], null));
                continue;
            }

            var executions = await Execute(step.Name, observed, authorizeElevation, cancellationToken).ConfigureAwait(false);
            if (executions.Any(static execution => execution.Outcome != ChangeOutcome.Applied))
            {
                reports.Add(new StepReport(step.Name, observed, executions, null));
                stopped = true;
                break;
            }

            var remaining = await step.Observe(cancellationToken).ConfigureAwait(false);
            reports.Add(new StepReport(step.Name, observed, executions, remaining));
            if (remaining.Kind != ObservationKind.Satisfied)
            {
                blocked = remaining.Kind == ObservationKind.Blocked;
                stopped = true;
                break;
            }
        }

        var complete = !stopped && (apply || pending == 0);
        return new ConvergenceReport(apply, reports, pending, blocked, complete);
    }

    private static async Task<IReadOnlyList<ChangeExecution>> Execute(
        string stepName, StepObservation observed, Func<string, PlannedChange, bool>? authorizeElevation, CancellationToken cancellationToken)
    {
        List<ChangeExecution> executions = [];
        foreach (var change in observed.PlannedChanges)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var execution = await ExecuteOne(stepName, change, authorizeElevation, cancellationToken).ConfigureAwait(false);
            executions.Add(execution);
            if (execution.Outcome != ChangeOutcome.Applied)
            {
                break;
            }
        }

        return executions;
    }

    private static async Task<ChangeExecution> ExecuteOne(
        string stepName, PlannedChange change, Func<string, PlannedChange, bool>? authorizeElevation, CancellationToken cancellationToken)
    {
        if (change.Privilege == ChangePrivilege.Unsupported)
        {
            return new ChangeExecution(stepName, change.Description, change.Privilege, ChangeOutcome.Unsupported, "The step cannot perform this change.");
        }

        if (change.Privilege == ChangePrivilege.Elevated && authorizeElevation?.Invoke(stepName, change) != true)
        {
            return new ChangeExecution(stepName, change.Description, change.Privilege, ChangeOutcome.ElevationDenied, "Elevation was not authorized for this change.");
        }

        try
        {
            var result = await change.Apply(cancellationToken).ConfigureAwait(false);
            return result.IsSuccess
                ? new ChangeExecution(stepName, change.Description, change.Privilege, ChangeOutcome.Applied, null)
                : new ChangeExecution(stepName, change.Description, change.Privilege, ChangeOutcome.Failed, result.ErrorDetails?.Detail);
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            return new ChangeExecution(
                stepName, change.Description, change.Privilege, ChangeOutcome.Failed, $"{exception.GetType().Name}: {exception.Message}");
        }
    }
}
