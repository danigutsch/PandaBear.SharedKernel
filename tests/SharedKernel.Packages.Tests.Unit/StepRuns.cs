using SharedKernel.Convergence;

namespace SharedKernel.Packages.Tests.Unit;

/// <summary>Runs convergence steps and describes how they ended.</summary>
internal static class StepRuns
{
    /// <summary>Runs an apply whose elevated changes are allowed or not.</summary>
    public static async Task<ConvergenceReport> Apply(bool allowElevation, params IConvergenceStep[] steps) =>
        await new ConvergenceRun(steps).Run(apply: true, (_, _) => allowElevation, TestContext.Current.CancellationToken);

    /// <summary>Returns each change with its outcome, in order.</summary>
    public static string[] Outcomes(this StepReport step) =>
        [.. step.Executions.Select(static change => $"{change.Description}: {change.Detail ?? change.Outcome.ToString()}")];

    /// <summary>Returns the planned changes.</summary>
    public static string[] Descriptions(this StepObservation observation) => [.. observation.PlannedChanges.Select(static change => change.Description)];

    /// <summary>Creates a step that does something when it is observed and never changes anything.</summary>
    public static IConvergenceStep Idle(string name, Action observing) => ConvergenceStep.From(name, _ =>
    {
        observing();
        return Task.FromResult(StepObservation.Satisfied());
    });
}
