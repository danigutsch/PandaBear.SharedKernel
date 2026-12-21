namespace SharedKernel.Results.Tests.Unit;

/// <summary>
/// Helpers that build invalid inputs for the result error tests.
/// </summary>
internal static class ResultErrorTestsHelpers
{
    /// <summary>Creates the validation error that reports a missing name under the <c>Name</c> field.</summary>
    public static ResultError NameRequiredError() =>
        new(
            "Validation failed",
            ResultErrorCodes.Invalid,
            new Dictionary<string, string[]>
            {
                ["Name"] = ["Name is required"],
            });

    /// <summary>
    /// Creates a validation error dictionary whose Name entry has a null message array.
    /// </summary>
    public static Dictionary<string, string[]> CreateValidationErrorsWithNullMessageArray() =>
        new Dictionary<string, string[]>
        {
            ["Name"] = NullArgumentData.StringArray(),
        };
}
