namespace SharedKernel.DispositionHold;

/// <summary>
/// Describes a hold search as of one instant. It owns the filter and the order so that every query implementation
/// selects the same holds.
/// </summary>
/// <param name="State">Keeps only holds in this state, or every hold when <see langword="null" />.</param>
/// <param name="Basis">Keeps only holds with this basis, or every basis when <see langword="null" />.</param>
/// <param name="ReleasedSince">Keeps only holds released at or after this instant, or ignores release time when <see langword="null" />.</param>
/// <param name="Now">The instant against which a review date is overdue. The Active, OverdueReview and Released states are disjoint.</param>
public sealed record HoldSearch(HoldReviewState? State, HoldBasis? Basis, DateTimeOffset? ReleasedSince, DateTimeOffset Now)
{
    /// <summary>Gets the scope that limits the search when supplied.</summary>
    public DispositionScope? Scope { get; init; }

    /// <summary>Gets a value indicating whether the search keeps only holds that restrain disposition at <see cref="Now" />.</summary>
    public bool RestrainingOnly { get; init; }

    /// <summary>Applies the filters and the stable order, oldest placement first and then by identifier.</summary>
    /// <param name="holds">The holds to search.</param>
    /// <returns>The matching holds in a stable order, as a query that a provider can translate.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="holds" /> is <see langword="null" />.</exception>
    public IQueryable<Hold> Apply(IQueryable<Hold> holds)
    {
        ArgumentNullException.ThrowIfNull(holds);

        var now = Now;
        var filtered = State switch
        {
            HoldReviewState.Active => holds.Where(hold => hold.ReleasedAt == null && hold.ReviewDueAt >= now),
            HoldReviewState.OverdueReview => holds.Where(hold => hold.ReleasedAt == null && hold.ReviewDueAt < now),
            HoldReviewState.Released => holds.Where(hold => hold.ReleasedAt != null),
            _ => holds,
        };

        if (Basis is { } basis)
        {
            filtered = filtered.Where(hold => hold.Basis == basis);
        }

        if (ReleasedSince is { } since)
        {
            filtered = filtered.Where(hold => hold.ReleasedAt >= since);
        }

        if (Scope is { } scope)
        {
            filtered = filtered.Where(hold => hold.Scope == scope);
        }

        if (RestrainingOnly)
        {
            filtered = filtered.WhereRestrainingAt(now);
        }

        return filtered.OrderBy(hold => hold.PlacedAt).ThenBy(hold => hold.Id);
    }
}
