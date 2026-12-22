namespace SharedKernel.DispositionHold.Abstractions.Tests.Unit;

/// <summary>Hold searches in named starting states, each filtering by one thing.</summary>
internal static class HoldSearches
{
    /// <summary>A search without filters.</summary>
    /// <param name="now">The search instant.</param>
    public static HoldSearch Unfiltered(DateTimeOffset now) => new(null, null, null, now);

    /// <summary>A search that filters by review state only.</summary>
    /// <param name="state">The review state to keep.</param>
    /// <param name="now">The search instant.</param>
    public static HoldSearch InReviewState(HoldReviewState state, DateTimeOffset now) => new(state, null, null, now);

    /// <summary>A search that filters by basis only.</summary>
    /// <param name="basis">The basis to keep.</param>
    /// <param name="now">The search instant.</param>
    public static HoldSearch WithBasis(HoldBasis basis, DateTimeOffset now) => new(null, basis, null, now);

    /// <summary>A search that keeps holds released at or after an instant.</summary>
    /// <param name="releasedSince">The earliest release instant to keep.</param>
    /// <param name="now">The search instant.</param>
    public static HoldSearch ReleasedSince(DateTimeOffset releasedSince, DateTimeOffset now) => new(null, null, releasedSince, now);
}
