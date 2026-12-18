namespace SharedKernel.Convergence.Tests.Unit;

/// <summary>A step that reports a blank name, which a run must refuse.</summary>
internal sealed class BlankNamedStep : IConvergenceStep
{
    /// <summary>Gets a blank name.</summary>
    public string Name => " ";

    /// <inheritdoc />
    public Task<StepObservation> Observe(CancellationToken cancellationToken) => Task.FromResult(StepObservation.Satisfied());
}
