namespace SharedKernel.Convergence.Tests.Unit;

/// <summary>A step that is always satisfied and counts how often a run observed it, to show that a run did or did not reach it.</summary>
/// <param name="name">The step name.</param>
internal sealed class CountedStep(string name) : IConvergenceStep
{
    /// <inheritdoc />
    public string Name { get; } = name;

    /// <summary>Gets how many times the step was observed.</summary>
    public int Observations { get; private set; }

    /// <inheritdoc />
    public Task<StepObservation> Observe(CancellationToken cancellationToken)
    {
        Observations++;
        return Task.FromResult(StepObservation.Satisfied());
    }
}
