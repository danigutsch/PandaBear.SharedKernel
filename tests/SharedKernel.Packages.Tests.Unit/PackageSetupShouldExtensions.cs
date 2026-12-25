namespace SharedKernel.Packages.Tests.Unit;

/// <summary>Assertions on the plans and reports of a setup.</summary>
internal static class PackageSetupShouldExtensions
{
    /// <summary>Asserts that nothing is pending and nothing is unknown.</summary>
    public static void ShouldBeSettled(this PackageSetupPlan plan)
    {
        plan.Steps.Select(static step => step.Description).ShouldBeEmpty();
        plan.Problems.Select(static problem => problem.Message).ShouldBeEmpty();
        plan.PendingCount.ShouldBe(0);
        plan.IsComplete.ShouldBeTrue();
    }

    /// <summary>Asserts the description of every pending step, in order.</summary>
    public static void ShouldHavePending(this PackageSetupPlan plan, params string[] descriptions) =>
        plan.Steps.Select(static step => step.Description).ShouldBe(descriptions, string.Join("; ", plan.Problems.Select(static problem => problem.Message)));

    /// <summary>Asserts that every attempt succeeded and nothing is pending.</summary>
    public static void ShouldBeComplete(this PackageSetupReport report)
    {
        report.Steps.Where(static step => step.Outcome != PackageChangeOutcome.Applied).Select(static step => step.Detail ?? step.Step.Description).ShouldBeEmpty();
        report.Packages.Where(static change => change.Outcome != PackageChangeOutcome.Applied).Select(static change => change.Detail ?? change.Change.ToString()).ShouldBeEmpty();
        report.Remaining.ShouldBeSettled();
        report.IsComplete.ShouldBeTrue();
    }
}
