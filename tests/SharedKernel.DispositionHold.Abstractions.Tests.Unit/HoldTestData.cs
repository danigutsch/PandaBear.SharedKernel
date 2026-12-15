namespace SharedKernel.DispositionHold.Abstractions.Tests.Unit;

/// <summary>
/// Builds holds with valid defaults for tests.
/// </summary>
internal static class HoldTestData
{
    /// <summary>Places a hold with valid defaults that individual tests override.</summary>
    /// <param name="scope">The scope, or a default document scope.</param>
    /// <param name="basis">The basis.</param>
    /// <param name="purposeCode">The purpose code.</param>
    /// <param name="authorityReference">The authority reference.</param>
    /// <param name="placedBy">The placing actor.</param>
    /// <param name="reviewDueAt">The review date, or six months after placement.</param>
    /// <param name="expiresAt">The optional expiry.</param>
    /// <param name="id">The identifier, or a new one.</param>
    /// <returns>The placed hold.</returns>
    public static Hold Place(
        DispositionScope? scope = null,
        HoldBasis basis = HoldBasis.LegalClaim,
        string purposeCode = "claim-defence",
        string authorityReference = "matter-ref-17",
        string placedBy = "actor-1",
        DateTimeOffset? reviewDueAt = null,
        DateTimeOffset? expiresAt = null,
        Guid? id = null)
    {
        var placed = new DateTimeOffset(2026, 11, 1, 9, 0, 0, TimeSpan.Zero);
        return Hold.Place(
            id ?? Guid.CreateVersion7(),
            scope ?? DispositionScope.From("document", "doc-1"),
            basis,
            purposeCode,
            authorityReference,
            placedBy,
            placed,
            placed.AddDays(1),
            reviewDueAt ?? placed.AddMonths(6),
            expiresAt);
    }

    /// <summary>Releases a hold at a time and returns it.</summary>
    /// <param name="hold">The hold to release.</param>
    /// <param name="at">The release time.</param>
    public static Hold Released(Hold hold, DateTimeOffset at)
    {
        hold.Release("actor-2", "claim-closed", at);

        return hold;
    }
}
