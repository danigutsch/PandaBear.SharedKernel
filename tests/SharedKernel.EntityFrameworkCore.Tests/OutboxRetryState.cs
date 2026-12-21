namespace SharedKernel.EntityFrameworkCore.Tests;

/// <summary>The publication and claim state of an outbox message, with the last publication error.</summary>
/// <param name="PublishedAt">When the message was published, or <see langword="null"/>.</param>
/// <param name="Attempts">How many publication attempts were counted.</param>
/// <param name="LastError">The error of the last failed publication, or <see langword="null"/>.</param>
/// <param name="ClaimedBy">The relay that holds the claim, or <see langword="null"/>.</param>
/// <param name="ClaimedUntil">When the claim expires, or <see langword="null"/>.</param>
internal sealed record OutboxRetryState(
    DateTimeOffset? PublishedAt,
    int Attempts,
    string? LastError,
    string? ClaimedBy,
    DateTimeOffset? ClaimedUntil)
{
    /// <summary>Verifies that no relay holds a claim.</summary>
    public void ShouldBeUnclaimed()
    {
        ClaimedBy.ShouldBeNull();
        ClaimedUntil.ShouldBeNull();
    }

    /// <summary>Verifies that the message was never published, never attempted, carries no error and is unclaimed.</summary>
    public void ShouldBeUntouched()
    {
        PublishedAt.ShouldBeNull();
        Attempts.ShouldBe(0);
        LastError.ShouldBeNull();
        ShouldBeUnclaimed();
    }
}
