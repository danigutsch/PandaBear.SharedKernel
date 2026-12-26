namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>Tests that a platform that a step cannot use is a result of the step.</summary>
[Trait(TestTraitNames.CapabilityName, "Workstation")]
public sealed class StepGuardTests
{
    [Fact]
    public async Task An_unsupported_platform_blocks_the_step()
    {
        // Act
        var observation = await StepGuard.Observe(static () => throw new PlatformNotSupportedException("The C library has no statx."));

        // Assert
        observation.Reason.ShouldBe("The C library has no statx.");
    }
}
