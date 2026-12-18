using SharedKernel.Results;

namespace SharedKernel.Convergence.Tests.Unit;

/// <summary>Builds the planned changes and observations that the convergence tests share.</summary>
internal static class ConvergenceSamples
{
    /// <summary>Plans an unprivileged change that runs <paramref name="apply"/> and succeeds.</summary>
    internal static PlannedChange Change(string description, Action apply) =>
        new(description, ChangePrivilege.Unprivileged, _ =>
        {
            apply();
            return Task.FromResult(Result.Ok());
        });

    /// <summary>Records that a step was observed, then returns its observation.</summary>
    internal static Task<StepObservation> Observed(List<string> order, string name, StepObservation observation)
    {
        order.Add(name);
        return Task.FromResult(observation);
    }
}
