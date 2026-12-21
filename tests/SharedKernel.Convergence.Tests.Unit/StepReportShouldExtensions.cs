namespace SharedKernel.Convergence.Tests.Unit;

/// <summary>Named expectations for the step reports that the apply tests read.</summary>
internal static class StepReportShouldExtensions
{
    /// <summary>Asserts that the step recorded exactly one change execution, that it failed, and that its detail is exactly the text.</summary>
    /// <param name="step">The step report.</param>
    /// <param name="detail">The expected failure detail.</param>
    public static void ShouldHaveFailedOnceWith(this StepReport step, string detail)
    {
        var execution = step.Executions.ShouldHaveSingleItem();
        execution.Outcome.ShouldBe(ChangeOutcome.Failed);
        execution.Detail.ShouldBe(detail);
    }
}
