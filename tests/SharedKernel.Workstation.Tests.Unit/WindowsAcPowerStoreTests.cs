using System.Runtime.Versioning;

namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>Tests the reads of <see cref="WindowsAcPowerStore"/> on a real Windows host. No test writes a setting.</summary>
[SupportedOSPlatform("windows")]
[Trait(TestTraitNames.CapabilityName, "AcPower")]
public sealed class WindowsAcPowerStoreTests
{
    [WindowsFact]
    public void The_active_scheme_has_readable_timeouts_and_no_marker_under_an_unused_key()
    {
        // Arrange
        WindowsAcPowerStore store = new($@"SOFTWARE\SharedKernelTests\{Guid.NewGuid():N}");

        // Act
        var scheme = store.ActiveScheme();
        _ = store.Read(scheme, AcPowerStep.Standby);
        _ = store.Read(scheme, AcPowerStep.Hibernate);
        var needsActivation = store.NeedsActivation(scheme);

        // Assert
        scheme.ShouldNotBe(Guid.Empty);
        needsActivation.ShouldBeFalse();
    }
}
