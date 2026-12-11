namespace SharedKernel.Testing.Tests;

/// <summary>
/// Tests that a missing host capability skips unless the run lists it in <see cref="HostCapabilities.RequiredVariable"/>, and fails
/// with the probe's reason when it does.
/// </summary>
[TestScope(TestScope.Unit)]
[Collection("Environment variables")]
public sealed class HostCapabilitiesTests
{
    private const string Reason = "The probe found nothing.";

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" , ")]
    [InlineData("shared-memory")]
    [InlineData("symbolic-links-extra")]
    public void Missing_capability_that_the_run_does_not_list_skips(string? required)
    {
        // Arrange
        using var variable = new EnvironmentVariableScope(HostCapabilities.RequiredVariable, required);

        // Act
        var available = HostCapabilities.Require(FileSystemProbes.SymbolicLinksCapability, available: false, Reason);

        // Assert
        available.ShouldBeFalse();
        HostCapabilities.IsRequired(FileSystemProbes.SymbolicLinksCapability).ShouldBeFalse();
    }

    [Theory]
    [InlineData("symbolic-links")]
    [InlineData("unix-tools, Symbolic-Links ,shared-memory")]
    [InlineData(",SYMBOLIC-LINKS,")]
    public void Missing_capability_that_the_run_lists_fails_with_the_probe_reason(string required)
    {
        // Arrange
        using var variable = new EnvironmentVariableScope(HostCapabilities.RequiredVariable, required);

        // Act
        var exception = new Action(() => HostCapabilities.Require(FileSystemProbes.SymbolicLinksCapability, available: false, Reason))
            .ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldBe(
            "The probe found nothing. REQUIRE_HOST_CAPABILITIES lists 'symbolic-links', so the test fails instead of skipping.");
        HostCapabilities.IsRequired(FileSystemProbes.SymbolicLinksCapability).ShouldBeTrue();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("symbolic-links")]
    public void Available_capability_runs_whether_or_not_the_run_lists_it(string? required)
    {
        // Arrange
        using var variable = new EnvironmentVariableScope(HostCapabilities.RequiredVariable, required);

        // Act
        var available = HostCapabilities.Require(FileSystemProbes.SymbolicLinksCapability, available: true, Reason);

        // Assert
        available.ShouldBeTrue();
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    public void Capability_and_reason_must_be_named(string name)
    {
        // Act
        var capability = new Action(() => HostCapabilities.Require(name, available: true, Reason)).ShouldThrow<ArgumentException>();
        var reason = new Action(() => HostCapabilities.Require(UnixTools.Capability, available: true, name)).ShouldThrow<ArgumentException>();
        var required = new Action(() => HostCapabilities.IsRequired(name)).ShouldThrow<ArgumentException>();

        // Assert
        capability.ParamName.ShouldBe("capability");
        reason.ParamName.ShouldBe("unavailableReason");
        required.ParamName.ShouldBe("capability");
    }

    [Fact]
    public void Probes_that_hold_still_answer_when_the_run_requires_their_capabilities()
    {
        // Arrange
        using var variable = new EnvironmentVariableScope(
            HostCapabilities.RequiredVariable,
            string.Join(',', UnixTools.Capability, FileSystemProbes.SymbolicLinksCapability, FileSystemProbes.AccessDenialCapability, FileSystemProbes.SharedMemoryCapability));
        bool[] unrequired;
        using (new EnvironmentVariableScope(HostCapabilities.RequiredVariable, null))
        {
            unrequired = [UnixTools.IsAvailable, FileSystemProbes.CanCreateSymbolicLinks, FileSystemProbes.CanDenyAccess, FileSystemProbes.IsSharedMemoryTmpfs, PlatformProbes.IsUnprivilegedUnix];
        }

        Func<bool>[] probes =
        [
            static () => UnixTools.IsAvailable,
            static () => FileSystemProbes.CanCreateSymbolicLinks,
            static () => FileSystemProbes.CanDenyAccess,
            static () => FileSystemProbes.IsSharedMemoryTmpfs,
            static () => PlatformProbes.IsUnprivilegedUnix,
        ];

        // Act
        var outcomes = probes.Select(static probe =>
        {
            var available = false;
            var exception = Record.Exception(() => available = probe());
            return exception?.GetType().Name ?? (available ? "runs" : "skips");
        }).ToArray();

        // Assert
        outcomes.ShouldBe(unrequired.Select(static holds => holds ? "runs" : nameof(InvalidOperationException)));
    }
}
