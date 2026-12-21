using SharedKernel.Results;

namespace SharedKernel.PageSections.Tests.Unit;

/// <summary>States what a test expects of a refused section, in the caller's words.</summary>
internal static class PageSectionErrorShouldExtensions
{
    /// <summary>Asserts that the refusal names exactly one field and gives it the message.</summary>
    /// <param name="error">The refusal.</param>
    /// <param name="field">The only field path the refusal may name.</param>
    /// <param name="message">The validation message of that field.</param>
    public static void ShouldOnlyReportValidationError(this ResultError? error, string field, string message)
    {
        PageSectionFixtures.Fields(error).ShouldBe([field]);
        error.ShouldHaveValidationError(field, message);
    }
}
