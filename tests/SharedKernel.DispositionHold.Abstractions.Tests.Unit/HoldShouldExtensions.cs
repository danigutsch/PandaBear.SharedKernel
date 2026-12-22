namespace SharedKernel.DispositionHold.Abstractions.Tests.Unit;

/// <summary>Assertions on the state of a <see cref="Hold"/>.</summary>
internal static class HoldShouldExtensions
{
    /// <summary>Asserts that the hold records the actor and the reason of its release.</summary>
    /// <param name="hold">The hold.</param>
    /// <param name="actor">The identifier of the actor that released it.</param>
    /// <param name="reasonCode">The reason code of the release.</param>
    public static void ShouldBeReleasedBy(this Hold hold, string actor, string reasonCode)
    {
        hold.ReleasedBy.ShouldBe(actor);
        hold.ReleaseReasonCode.ShouldBe(reasonCode);
    }
}
