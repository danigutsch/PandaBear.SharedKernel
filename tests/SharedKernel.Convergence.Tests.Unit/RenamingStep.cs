namespace SharedKernel.Convergence.Tests.Unit;

/// <summary>A step whose <see cref="Name"/> is different every time it is read, to show that a run captures names once.</summary>
internal sealed class RenamingStep : IConvergenceStep
{
    private int reads;

    /// <summary>Gets a name that changes on every read.</summary>
    public string Name => $"step-{reads++}";

    /// <inheritdoc />
    public Task<StepObservation> Observe(CancellationToken cancellationToken) => Task.FromResult(StepObservation.Satisfied());
}
