using SharedKernel.Results;

namespace SharedKernel.Offerings.Tests.Unit;

/// <summary>Assertions on the result of creating an offering.</summary>
internal static class OfferingResultShouldExtensions
{
    /// <summary>Asserts that creating the offering was refused and returns the error that explains why.</summary>
    /// <typeparam name="TValue">The type of the offering.</typeparam>
    /// <param name="result">The result of creating the offering.</param>
    /// <returns>The error of the refused creation.</returns>
    public static ResultError? ShouldBeRefused<TValue>(this Result<TValue> result)
        where TValue : notnull
    {
        result.IsFailure.ShouldBeTrue();
        return result.ErrorDetails;
    }
}
