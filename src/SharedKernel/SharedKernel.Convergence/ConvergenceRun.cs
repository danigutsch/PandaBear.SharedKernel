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
    /// <param name="apply">Applies the planned changes; a preview never calls an apply action.</param>
    /// <param name="authorizeElevation">Approves elevation for a step name and change.</param>
    /// <param name="cancellationToken">Cancels the run before the next observation or change.</param>
    /// <returns>What the run saw and did.</returns>
    /// <exception cref="NotSupportedException"><paramref name="apply"/> is <see langword="true"/>; applying is not implemented yet.</exception>
    public async Task<ConvergenceReport> Run(
        bool apply = false, Func<string, PlannedChange, bool>? authorizeElevation = null, CancellationToken cancellationToken = default)
    {
        if (apply)
        {
            throw new NotSupportedException("Applying is not implemented yet.");
        }

        List<StepReport> reports = [];
        var pending = 0;
        var blocked = false;
        foreach (var step in steps)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var observed = await step.Observe(cancellationToken).ConfigureAwait(false);
            reports.Add(new StepReport(step.Name, observed, [], null));
            if (observed.Kind == ObservationKind.Blocked)
            {
                blocked = true;
                break;
            }

            pending += observed.PlannedChanges.Count;
        }

        return new ConvergenceReport(false, reports, pending, blocked, !blocked && pending == 0);
    }
}
