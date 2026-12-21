namespace SharedKernel.EntityFrameworkCore.Tests;

/// <summary>What the replay of a poisoned transport message found and did.</summary>
/// <param name="PoisonedBefore">How many messages were poisoned for the consumer before the replay.</param>
/// <param name="Released">Whether the replay released the requested message.</param>
internal sealed record PoisonedReplay(int PoisonedBefore, bool Released)
{
    /// <summary>Verifies that exactly one message was poisoned and the replay released it.</summary>
    public void ShouldHaveReleasedTheOnlyPoisonedMessage()
    {
        PoisonedBefore.ShouldBe(1);
        Released.ShouldBeTrue();
    }
}
