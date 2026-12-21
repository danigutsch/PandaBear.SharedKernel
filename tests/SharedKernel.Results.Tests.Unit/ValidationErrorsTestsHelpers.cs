using System.Reflection;

namespace SharedKernel.Results.Tests.Unit;

/// <summary>
/// Reflection helper that builds malformed invalid results for the validation error tests.
/// </summary>
internal static class ValidationErrorsTestsHelpers
{
    /// <summary>Creates a collection that already holds the invalid result reporting a missing name.</summary>
    public static ValidationErrors WithNameRequired()
    {
        var errors = new ValidationErrors();
        errors.Add(Result.Invalid("Validation failed", "Name", "Name is required"));
        return errors;
    }

    /// <summary>
    /// Invokes the non-public Result constructor to build an Invalid result with the given error, which may be null or lack validation details.
    /// </summary>
    /// <param name="error">The error to store on the Invalid result, or null.</param>
    public static Result CreateMalformedInvalidResult(ResultError? error)
    {
        var constructor = typeof(Result).GetConstructor(
            BindingFlags.Instance | BindingFlags.NonPublic,
            binder: null,
            types: [typeof(ResultStatus), typeof(ResultError)],
            modifiers: null);

        _ = constructor.ShouldNotBeNull();
        return (Result)constructor.Invoke([ResultStatus.Invalid, error]);
    }
}
