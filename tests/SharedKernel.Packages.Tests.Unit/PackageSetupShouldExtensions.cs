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

    /// <summary>Asserts that one step failed for a reason that contains <paramref name="reason"/>.</summary>
    public static void ShouldHaveFailedStep(this PackageSetupReport report, string reason)
    {
        report.IsComplete.ShouldBeFalse();
        var failed = report.Steps.ShouldHaveSingleItem(static step => step.Outcome == PackageChangeOutcome.Failed);
        failed.Detail.ShouldNotBeNull().ShouldContain(reason, StringComparison.Ordinal);
    }

    /// <summary>Asserts that nothing is pending because of one problem that contains <paramref name="reason"/>.</summary>
    public static void ShouldBeBlocked(this PackageSetupPlan plan, string reason)
    {
        plan.Steps.Select(static step => step.Description).ShouldBeEmpty();
        plan.Problems.ShouldHaveSingleItem().Message.ShouldContain(reason, StringComparison.Ordinal);
        plan.IsComplete.ShouldBeFalse();
    }

    /// <summary>Asserts that Homebrew is unusable because of <paramref name="reason"/>, and that neither <c>brew</c> nor <c>sudo</c> started.</summary>
    public static void ShouldNeverStartHomebrew(this PackageSetupReport report, DesktopScenario scenario, string reason)
    {
        report.IsComplete.ShouldBeFalse();
        report.Remaining.Packages.MissingTools.ShouldHaveSingleItem().Detail.ShouldBe(reason);
        scenario.Host.Writes.ShouldBeEmpty();
        scenario.ProgramsNamed("brew").ShouldBeEmpty();
        scenario.ProgramsNamed("sudo").ShouldBeEmpty();
    }
}
