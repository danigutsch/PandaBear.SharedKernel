namespace SharedKernel.CI.GitHub.Tests.Unit;

/// <summary>Assertions on what a request to rerun a cancelled run did.</summary>
internal static class CancelledRunShouldExtensions
{
    /// <summary>Verifies that the run was rerun with the last of the expected requests.</summary>
    public static void ShouldHaveRerun(this CancelledRunOutcome outcome, CancelledRunScenario scenario)
    {
        outcome.Rerun.ShouldBeTrue(outcome.Reason);
        scenario.RequestedUrls.ShouldBe(CancelledRunScenario.AllRequests);
    }

    /// <summary>Verifies that the run was left cancelled for <paramref name="reason"/> and that no request changed anything.</summary>
    public static void ShouldHaveLeftCancelled(this CancelledRunOutcome outcome, CancelledRunScenario scenario, string reason)
    {
        outcome.Rerun.ShouldBeFalse(outcome.Reason);
        outcome.Reason.ShouldContain(reason, StringComparison.Ordinal);
        scenario.RequestedMethods.ShouldAllSatisfy(static method => method.ShouldStartWith("GET ", StringComparison.Ordinal));
    }
}
