namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>A step that plans at most one change, so a test can apply the change of an internal type as a consumer does.</summary>
/// <param name="plan">Returns the change, or <see langword="null"/>.</param>
internal sealed class OneChangeStep(Func<CancellationToken, Task<PlannedChange?>> plan) : IConvergenceStep
{
    /// <inheritdoc />
    public string Name => "one-change";

    /// <inheritdoc />
    public async Task<StepObservation> Observe(CancellationToken cancellationToken) => await StepGuard.Observe(async () =>
        await plan(cancellationToken) is { } change ? StepObservation.Changes([change]) : StepObservation.Satisfied());
}
