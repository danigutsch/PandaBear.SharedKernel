using SharedKernel.Processes;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Exercises the compare-and-swap used by the native locked service transaction.</summary>
public sealed class ServiceClaimTests
{
    [LinuxTheory]
    [InlineData("changed", "-", "-")]
    [InlineData("-", "changed", "-")]
    [InlineData("-", "-", "superseded")]
    public async Task Stale_artifact_or_credentials_stop_before_the_privileged_transaction(string expectedDigest, string expectedCredentials, string expectedAttempt)
    {
        // Arrange
        var absent = "/var/lib/unused-claim-" + Guid.NewGuid().ToString("N") + "/state";
        var command = ServiceGuest.Script(GuestServiceFiles.Apply, absent, "host", "project", expectedDigest, expectedCredentials, "digest", "credentials", "1", "", "", "helper-image", expectedAttempt, "attempt");

        // Act
        var result = await new SystemProcessRunner().Run(command, null, TestContext.Current.CancellationToken);

        // Assert
        result.ExitCode.ShouldBe(75);
        Directory.Exists(absent).ShouldBeFalse();
    }
}
