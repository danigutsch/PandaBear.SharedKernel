using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;

namespace SharedKernel.Workstation.Tool.Tests.Component;

/// <summary>Tests that the commands check the access control lists of the configuration on a real Windows, and which of them can skip that.</summary>
[Trait(TestTraitNames.CapabilityName, "WorkstationCommands")]
[SupportedOSPlatform("windows")]
public sealed class WindowsConfigurationTests
{
    private const string Refusal = "must be a file that only the account, administrators, and the system can change.";

    [WindowsFact]
    public async Task A_configuration_that_another_account_can_change_is_refused_by_every_command_of_an_ordinary_process()
    {
        // Arrange
        using WorkstationHarness harness = new(string.Empty) { IsWindows = true };
        FileInfo file = new(Path.Join(harness.Root, WorkstationConfiguration.RelativePath));
        var security = file.GetAccessControl();
        security.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.WorldSid, null), FileSystemRights.Write, AccessControlType.Allow));
        file.SetAccessControl(security);

        // Act
        var firewall = await harness.Run("hyperv-firewall", "plan", "--distribution", "Example");
        var homeFiles = await harness.Run("home-files", "plan");
        var engine = await harness.Run("engine", "client", "plan");

        // Assert
        firewall.ExitCode.ShouldBe(ToolExitCodes.NoResult);
        firewall.Error.ShouldContain(Refusal, StringComparison.Ordinal);
        homeFiles.ExitCode.ShouldBe(ToolExitCodes.NoResult);
        homeFiles.Error.ShouldContain(Refusal, StringComparison.Ordinal);
        engine.ExitCode.ShouldBe(ToolExitCodes.NoResult);
        engine.Error.ShouldContain(Refusal, StringComparison.Ordinal);
        harness.Commands.ShouldBeEmpty();
    }

    [WindowsFact]
    public async Task A_command_that_only_changes_what_belongs_to_the_account_reads_such_a_configuration_when_asked_to_skip_the_check()
    {
        // Arrange
        using WorkstationHarness harness = new(string.Empty) { IsWindows = true };
        FileInfo file = new(Path.Join(harness.Root, WorkstationConfiguration.RelativePath));
        var security = file.GetAccessControl();
        security.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.WorldSid, null), FileSystemRights.Write, AccessControlType.Allow));
        file.SetAccessControl(security);

        // Act
        var homeFiles = await harness.Run("home-files", "plan", "--skip-access-check");

        // Assert
        homeFiles.ShouldFail(ToolExitCodes.NoResult, ".config/sharedkernel-workstation.json has no homeFiles section, which this command needs.");
    }
}
