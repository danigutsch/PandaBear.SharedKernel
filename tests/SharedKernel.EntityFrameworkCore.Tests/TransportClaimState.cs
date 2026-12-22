namespace SharedKernel.EntityFrameworkCore.Tests;

/// <summary>The consumption and claim state of a transport message.</summary>
/// <param name="ProcessedAt">When the message was processed, or <see langword="null"/>.</param>
/// <param name="Attempts">How many consume attempts were counted.</param>
/// <param name="LastAttemptAt">When the last attempt ran, or <see langword="null"/>.</param>
/// <param name="ClaimedBy">The consumer that holds the claim, or <see langword="null"/>.</param>
/// <param name="ClaimedUntil">When the claim expires, or <see langword="null"/>.</param>
internal sealed record TransportClaimState(
    DateTimeOffset? ProcessedAt,
    int Attempts,
    DateTimeOffset? LastAttemptAt,
    string? ClaimedBy,
    DateTimeOffset? ClaimedUntil)
{
    /// <summary>Verifies that the message was never processed, never attempted and never claimed.</summary>
    public void ShouldBeUntouched()
    {
        ProcessedAt.ShouldBeNull();
        Attempts.ShouldBe(0);
        LastAttemptAt.ShouldBeNull();
        ClaimedBy.ShouldBeNull();
        ClaimedUntil.ShouldBeNull();
    }
}
