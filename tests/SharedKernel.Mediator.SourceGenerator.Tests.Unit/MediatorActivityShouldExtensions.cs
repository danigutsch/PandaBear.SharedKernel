using System.Diagnostics;

namespace SharedKernel.Mediator.SourceGenerator.Tests.Unit;

/// <summary>Assertions about how a mediator activity ended. None records exception content as an event.</summary>
internal static class MediatorActivityShouldExtensions
{
    /// <summary>Asserts that the activity ended with status Ok and the success outcome.</summary>
    /// <param name="span">The stopped activity.</param>
    public static void ShouldHaveSucceeded(this Activity span) =>
        span.ShouldHaveEnded(ActivityStatusCode.Ok, MediatorTelemetry.OutcomeSuccess, errorType: null);

    /// <summary>Asserts that the activity ended with status Unset and the cancelled outcome.</summary>
    /// <param name="span">The stopped activity.</param>
    public static void ShouldHaveBeenCancelled(this Activity span) =>
        span.ShouldHaveEnded(ActivityStatusCode.Unset, MediatorTelemetry.OutcomeCancelled, errorType: null);

    /// <summary>Asserts that the activity ended with status Error, the error outcome and the error type.</summary>
    /// <param name="span">The stopped activity.</param>
    /// <param name="errorType">The expected full name of the exception type.</param>
    public static void ShouldHaveFailed(this Activity span, string errorType) =>
        span.ShouldHaveEnded(ActivityStatusCode.Error, MediatorTelemetry.OutcomeError, errorType);

    private static void ShouldHaveEnded(this Activity span, ActivityStatusCode status, string outcome, string? errorType)
    {
        span.Status.ShouldBe(status);
        span.StatusDescription.ShouldBeNull();
        span.GetTagItem(MediatorTelemetry.TagOutcome).ShouldBe(outcome);
        span.GetTagItem(MediatorTelemetry.TagErrorType).ShouldBe(errorType);
        span.Events.ShouldNotContain(static evt => evt.Name == "exception");
    }
}
