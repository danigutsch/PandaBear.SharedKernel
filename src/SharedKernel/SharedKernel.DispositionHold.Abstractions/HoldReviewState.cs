namespace SharedKernel.DispositionHold;

/// <summary>Names the review states that a hold search can filter by. The states are disjoint.</summary>
public enum HoldReviewState
{
    /// <summary>The hold is not released and its review date is at or after the search instant.</summary>
    Active,

    /// <summary>The hold is not released and its review date is strictly before the search instant.</summary>
    OverdueReview,

    /// <summary>The hold was released.</summary>
    Released,
}
