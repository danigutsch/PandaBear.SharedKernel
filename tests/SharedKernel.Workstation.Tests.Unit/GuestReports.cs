namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>Finds the parts of the report of a guest run.</summary>
internal static class GuestReports
{
    /// <summary>Returns the report of one step.</summary>
    public static StepReport Step(this ConvergenceReport report, string name) => report.Steps.Single(step => step.Name == name);

    /// <summary>Returns why a step is blocked, or an empty text.</summary>
    public static string BlockedReason(this ConvergenceReport report, string name) => report.Step(name).Observed.Reason ?? string.Empty;

    /// <summary>Returns why the last change of a step failed, or an empty text.</summary>
    public static string FailureOf(this ConvergenceReport report, string name) =>
        report.Step(name).Executions is [.., var last] ? last.Detail ?? string.Empty : string.Empty;

    /// <summary>Returns why a run did not end well.</summary>
    public static string Problems(this ConvergenceReport report) => string.Join('\n', report.Steps.Select(static step =>
        $"{step.Name}: {step.Observed.Reason ?? step.Remaining?.Reason} {string.Join("; ", step.Executions.Select(static execution => execution.Detail))}"));

    /// <summary>Returns the entries that also are in <paramref name="wanted"/>, in the order in which they first ran.</summary>
    public static string[] Among(this IEnumerable<string> commands, params string[] wanted) => [.. commands.Where(wanted.Contains).Distinct()];
}
