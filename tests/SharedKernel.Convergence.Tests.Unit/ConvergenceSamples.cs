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

    /// <summary>
    /// Builds a step that plans one unprivileged change per description until every change has been applied, then reports satisfied.
    /// Each applied change appends its description to <paramref name="log"/>.
    /// </summary>
    internal static IConvergenceStep StepWithChanges(string name, List<string> log, params string[] descriptions)
    {
        var done = new HashSet<string>(StringComparer.Ordinal);
        return ConvergenceStep.From(name, _ =>
        {
            var remaining = descriptions.Where(description => !done.Contains(description)).ToArray();
            if (remaining.Length == 0)
            {
                return Task.FromResult(StepObservation.Satisfied());
            }

            return Task.FromResult(StepObservation.Changes(
            [
                .. remaining.Select(description => new PlannedChange(description, ChangePrivilege.Unprivileged, _ =>
                {
                    log.Add(description);
                    done.Add(description);
                    return Task.FromResult(Result.Ok());
                })),
            ]));
        });
    }

    /// <summary>Builds a step that always plans the given changes, whatever has been applied.</summary>
    internal static IConvergenceStep StepAlwaysPlanning(string name, params PlannedChange[] changes) =>
        ConvergenceStep.From(name, _ => Task.FromResult(StepObservation.Changes(changes)));

    /// <summary>Plans a change with the given privilege whose action returns what <paramref name="apply"/> returns.</summary>
    internal static PlannedChange Planned(string description, ChangePrivilege privilege, Func<Result> apply) =>
        new(description, privilege, _ => Task.FromResult(apply()));
}
