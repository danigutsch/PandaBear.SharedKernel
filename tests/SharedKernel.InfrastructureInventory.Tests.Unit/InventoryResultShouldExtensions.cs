using SharedKernel.Results;

namespace SharedKernel.InfrastructureInventory.Tests.Unit;

/// <summary>Names the expectations the inventory tests state about a validation or rendering result.</summary>
internal static class InventoryResultShouldExtensions
{
    /// <summary>Asserts that validation succeeded exactly when <paramref name="valid"/> is true.</summary>
    /// <param name="result">The validation result.</param>
    /// <param name="valid">Whether the declaration is expected to be accepted.</param>
    public static void ShouldBeAcceptedWhen(this Result result, bool valid) =>
        result.IsSuccess.ShouldBe(valid, "reported fields: " + string.Join(", ", result.ValidationErrors().Keys));

    /// <summary>Asserts that validation reported an error for every named field, among any others.</summary>
    /// <param name="result">The validation result.</param>
    /// <param name="fields">The field names that must carry an error.</param>
    public static void ShouldReportFields(this Result result, params string[] fields)
    {
        var reported = result.ValidationErrors().Keys;
        foreach (var field in fields)
        {
            reported.ShouldContain(field, "reported fields: " + string.Join(", ", reported));
        }
    }

    /// <summary>Asserts that validation reported errors for exactly the named fields, in order.</summary>
    /// <param name="result">The validation result.</param>
    /// <param name="fields">The field names, in the order they are reported.</param>
    public static void ShouldReportOnlyFields(this Result result, params string[] fields) =>
        result.ValidationErrors().Keys.ShouldBe(fields);
}
