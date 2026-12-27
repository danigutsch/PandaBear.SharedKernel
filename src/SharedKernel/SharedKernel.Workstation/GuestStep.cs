using SharedKernel.Convergence;

namespace SharedKernel.Workstation;

/// <summary>A step of the setup of a guest. It needs the step before it.</summary>
/// <param name="name">The name of the step.</param>
/// <param name="run">What the steps share.</param>
internal abstract class GuestStep(string name, GuestRun run) : IConvergenceStep
{
    /// <inheritdoc />
    public string Name { get; } = name;

    /// <summary>Gets what the steps share.</summary>
    protected GuestRun Run { get; } = run;

    /// <inheritdoc />
    public async Task<StepObservation> Observe(CancellationToken cancellationToken) =>
        await StepGuard.Observe(async () => await Plan(cancellationToken).ConfigureAwait(false)).ConfigureAwait(false);

    /// <summary>Observes the step. An exception that describes the host blocks it.</summary>
    protected abstract Task<StepObservation> Plan(CancellationToken cancellationToken);

    /// <summary>Returns a change that root makes.</summary>
    protected static PlannedChange Elevated(string description, Func<CancellationToken, Task> apply) =>
        StepGuard.Change(description, ChangePrivilege.Elevated, apply);
}
