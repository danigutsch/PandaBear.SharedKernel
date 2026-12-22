namespace SharedKernel.EntityFrameworkCore.Tests;

/// <summary>The publication and claim state of an outbox message, with the time of the last publication attempt.</summary>
/// <param name="PublishedAt">When the message was published, or <see langword="null"/>.</param>
/// <param name="Attempts">How many publication attempts were counted.</param>
/// <param name="LastAttemptAt">When the last attempt ran, or <see langword="null"/>.</param>
/// <param name="ClaimedBy">The relay that holds the claim, or <see langword="null"/>.</param>
/// <param name="ClaimedUntil">When the claim expires, or <see langword="null"/>.</param>
internal sealed record OutboxClaimState(
    DateTimeOffset? PublishedAt,
    int Attempts,
    DateTimeOffset? LastAttemptAt,
    string? ClaimedBy,
    DateTimeOffset? ClaimedUntil)
{
    /// <summary>Verifies that the message was never published, never attempted and never claimed.</summary>
    public void ShouldBeUntouched()
    {
        PublishedAt.ShouldBeNull();
        Attempts.ShouldBe(0);
        LastAttemptAt.ShouldBeNull();
        ClaimedBy.ShouldBeNull();
        ClaimedUntil.ShouldBeNull();
    }
}
