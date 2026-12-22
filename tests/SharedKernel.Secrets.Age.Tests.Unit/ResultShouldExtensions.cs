using SharedKernel.Results;

namespace SharedKernel.Secrets.Age.Tests.Unit;

/// <summary>Assertions on the results of the age adapter.</summary>
internal static class ResultShouldExtensions
{
    /// <summary>Asserts that the result failed with exactly the given error detail.</summary>
    /// <typeparam name="T">The value type of the result.</typeparam>
    /// <param name="result">The result to check.</param>
    /// <param name="detail">The expected detail text.</param>
    public static void ShouldFailWithDetail<T>(this Result<T> result, string detail)
        where T : notnull =>
        result.ErrorDetails.ShouldNotBeNull().Detail.ShouldBe(detail);
}
