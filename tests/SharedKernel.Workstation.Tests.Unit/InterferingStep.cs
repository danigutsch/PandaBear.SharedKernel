namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>Runs another program's change between the observation of a step and its first change.</summary>
/// <param name="step">The step.</param>
/// <param name="interfere">The change of the other program.</param>
internal sealed class InterferingStep(IConvergenceStep step, Action interfere) : IConvergenceStep
{
    /// <inheritdoc />
    public string Name => step.Name;

    /// <inheritdoc />
    public async Task<StepObservation> Observe(CancellationToken cancellationToken)
    {
        var observation = await step.Observe(cancellationToken);
        interfere();
        return observation;
    }
}
