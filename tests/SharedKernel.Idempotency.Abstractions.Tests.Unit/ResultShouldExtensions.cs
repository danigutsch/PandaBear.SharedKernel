namespace SharedKernel.Idempotency.Abstractions.Tests.Unit;

/// <summary>Assertions on the results of the idempotent command runner.</summary>
internal static class ResultShouldExtensions
{
    /// <summary>Asserts that the result carries error details with the given code.</summary>
    /// <typeparam name="T">The value type of the result.</typeparam>
    /// <param name="result">The result to check.</param>
    /// <param name="code">The expected error code.</param>
    public static void ShouldHaveErrorCode<T>(this Result<T> result, string code)
        where T : notnull =>
        result.ErrorDetails.ShouldNotBeNull().Code.ShouldBe(code);
}
