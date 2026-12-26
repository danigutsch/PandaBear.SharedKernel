using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;

namespace SharedKernel.Workstation.Tool.Tests.Component;

/// <summary>Tests which commands check the access control lists of the configuration on a real Windows.</summary>
[Trait(TestTraitNames.CapabilityName, "WorkstationCommands")]
[SupportedOSPlatform("windows")]
public sealed class WindowsConfigurationTests
{
    [WindowsFact]
    public async Task Only_a_command_that_starts_a_declared_program_checks_the_configuration_of_an_ordinary_process()
    {
        // Arrange
        using WorkstationHarness harness = new(string.Empty) { IsWindows = true };
        FileInfo file = new(Path.Join(harness.Root, WorkstationConfiguration.RelativePath));
        var security = file.GetAccessControl();
        security.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.WorldSid, null), FileSystemRights.Write, AccessControlType.Allow));
        file.SetAccessControl(security);

        // Act
        var firewall = await harness.Run("hyperv-firewall", "plan", "--distribution", "Example");
        var converge = await harness.Run("converge", "plan");
        var homeFiles = await harness.Run("home-files", "plan");

        // Assert
        firewall.ExitCode.ShouldBe(ToolExitCodes.NoResult);
        firewall.Error.ShouldContain("must be a file that only the account, administrators, and the system can change.", StringComparison.Ordinal);
        converge.ExitCode.ShouldBe(ToolExitCodes.NoResult);
        converge.Error.ShouldBe(firewall.Error);
        homeFiles.ShouldFail(ToolExitCodes.NoResult, ".config/sharedkernel-workstation.json has no homeFiles section, which this command needs.");
        harness.Commands.ShouldBeEmpty();
    }
}
