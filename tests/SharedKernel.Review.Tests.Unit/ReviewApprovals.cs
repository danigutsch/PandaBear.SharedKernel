namespace SharedKernel.Review.Tests.Unit;

/// <summary>Starting states of a review in which a lane is already approved.</summary>
internal static class ReviewApprovals
{
    private static readonly DateTimeOffset ApprovedAt = new(2026, 11, 17, 10, 0, 0, TimeSpan.Zero);

    /// <summary>Records an approval of <paramref name="lane"/> by <c>reviewer-1</c> with reason <c>verified</c>; setup that fails because the lane or revision is not current throws.</summary>
    /// <param name="history">The review before the approval.</param>
    /// <param name="revision">The revision that is approved.</param>
    /// <param name="lane">The lane that is approved.</param>
    /// <returns>The review after the approval.</returns>
    public static ReviewHistory Approve(this ReviewHistory history, ReviewRevision revision, string lane) =>
        history.RecordHumanDecision(revision, lane, ReviewDecision.Approved, "reviewer-1", ApprovedAt, "verified").ShouldBeSuccess();
}
