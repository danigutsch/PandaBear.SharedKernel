namespace SharedKernel.CI.Tests.Component;

/// <summary>Assertions on what a selection plan decided.</summary>
internal static class SelectionPlanShouldExtensions
{
    /// <summary>Verifies that <paramref name="plan"/> fell back to full validation for exactly <paramref name="reason"/>.</summary>
    public static void ShouldRequireFullValidation(this SelectionPlan plan, string reason)
    {
        plan.FullValidation.ShouldBeTrue();
        plan.Reasons.ShouldBe([reason]);
    }

    /// <summary>Verifies that <paramref name="plan"/> fell back to full validation for one reason that mentions <paramref name="detail"/>.</summary>
    public static void ShouldRequireFullValidationMentioning(this SelectionPlan plan, string detail)
    {
        plan.FullValidation.ShouldBeTrue();
        plan.Reasons.ShouldHaveSingleItem().ShouldContain(detail, StringComparison.Ordinal);
    }
}
