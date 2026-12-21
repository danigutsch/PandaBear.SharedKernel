using SharedKernel.Results;

namespace SharedKernel.Convergence.Tests.Unit;

/// <summary>Builds the steps that the dependency tests share.</summary>
internal static class DependencySamples
{
    /// <summary>Builds a step whose first change fails and whose second succeeds.</summary>
    public static DeclaredStep Failing(string name, IReadOnlyList<string>? requires = null, bool independentChanges = false) =>
        new DeclaredStep(
            name,
            _ => Task.FromResult(StepObservation.Changes(
            [
                ConvergenceSamples.Planned($"{name} first", ChangePrivilege.Unprivileged, () => Result.Conflict("it failed")),
                ConvergenceSamples.Planned($"{name} second", ChangePrivilege.Unprivileged, () => Result.Ok()),
            ])),
            requires,
            independentChanges);

    /// <summary>Builds a step that records that it was observed and is already satisfied.</summary>
    public static DeclaredStep Counting(string name, List<string> observed, IReadOnlyList<string>? requires = null) =>
        new DeclaredStep(name, async _ => await ConvergenceSamples.Observed(observed, name, StepObservation.Satisfied()).ConfigureAwait(false), requires);
}
