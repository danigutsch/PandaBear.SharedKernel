namespace SharedKernel.Review.Tests.Unit;

/// <summary>Assertions on the outcome of a review history operation, in the words of the review rules.</summary>
internal static class ReviewResultShouldExtensions
{
    /// <summary>Asserts that the operation conflicts with the state of the review: out of order, repeated, stale or after changes were requested.</summary>
    /// <param name="actual">The outcome.</param>
    public static void ShouldBeConflict(this Result<ReviewHistory> actual) =>
        actual.ShouldBeFailure(ResultStatus.Conflict, ResultErrorCodes.Conflict);

    /// <summary>Asserts that the operation was refused as invalid input or invalid persisted evidence.</summary>
    /// <param name="actual">The outcome.</param>
    public static void ShouldBeInvalid(this Result<ReviewHistory> actual) =>
        actual.ShouldBeFailure(ResultStatus.Invalid, ResultErrorCodes.Invalid);
}
