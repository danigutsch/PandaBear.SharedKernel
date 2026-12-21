using SharedKernel.Results;

namespace SharedKernel.ContentRights.Tests.Unit;

/// <summary>States what a test expects of a failed result's validation errors, in the caller's words.</summary>
internal static class ResultErrorShouldExtensions
{
    /// <summary>Asserts that the failure reports a validation error for the field.</summary>
    /// <param name="error">The error details of the failed result.</param>
    /// <param name="field">The field name that the validation error is keyed by.</param>
    public static void ShouldReportValidationFor(this ResultError? error, string field) =>
        error.ShouldNotBeNull().ValidationErrors.ShouldNotBeNull().ContainsKey(field).ShouldBeTrue();
}
