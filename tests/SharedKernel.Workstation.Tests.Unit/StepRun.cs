namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>Plans or applies one step, as a consumer does.</summary>
internal static class StepRun
{
    /// <summary>Observes the step without changing anything.</summary>
    public static async Task<StepObservation> Plan(IConvergenceStep step)
    {
        var report = await new ConvergenceRun([step]).Run(cancellationToken: TestContext.Current.CancellationToken);
        return report.Steps.ShouldHaveSingleItem().Observed;
    }

    /// <summary>Applies the step with elevation allowed.</summary>
    public static async Task<ConvergenceReport> Apply(IConvergenceStep step) =>
        await new ConvergenceRun([step]).Run(apply: true, static (_, _) => true, TestContext.Current.CancellationToken);

    /// <summary>Applies the step with elevation allowed, on a host that something else changes between the plan and the first change.</summary>
    public static async Task<ConvergenceReport> ApplyAfter(IConvergenceStep step, Action change) =>
        await new ConvergenceRun([step]).Run(
            apply: true,
            (_, _) =>
            {
                change();
                return true;
            },
            TestContext.Current.CancellationToken);

    /// <summary>Checks that a plan finds nothing to change.</summary>
    public static async Task ShouldBeSatisfied(IConvergenceStep step)
    {
        var observation = await Plan(step);
        observation.ShouldBeSatisfied();
    }

    /// <summary>Checks that an observation found nothing to change.</summary>
    public static void ShouldBeSatisfied(this StepObservation observation)
    {
        ArgumentNullException.ThrowIfNull(observation);
        observation.Kind.ShouldBe(ObservationKind.Satisfied, observation.Reason ?? string.Join(", ", observation.Descriptions()));
    }

    /// <summary>Returns the descriptions of the planned changes.</summary>
    public static string[] Descriptions(this StepObservation observation) => [.. observation.PlannedChanges.Select(static change => change.Description)];

    /// <summary>Returns why the last change of the only step failed.</summary>
    public static string? Failure(this ConvergenceReport report) => report.Steps[0].Executions is [.., var last] ? last.Detail : null;
}
