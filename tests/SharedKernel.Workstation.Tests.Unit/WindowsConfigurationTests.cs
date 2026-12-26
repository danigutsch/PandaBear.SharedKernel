using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;

namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>Tests which configuration is trusted with the access control lists of a real Windows.</summary>
[Trait(TestTraitNames.CapabilityName, "WorkstationConfiguration")]
[SupportedOSPlatform("windows")]
public sealed class WindowsConfigurationTests
{
    [WindowsFact]
    public async Task A_configuration_that_only_the_account_can_change_is_trusted()
    {
        // Arrange
        using var root = ConfiguredRoot.Create("""{ "version": 1 }""");

        // Act
        var configuration = await WorkstationConfiguration.ReadTrusted(root.Path, TestContext.Current.CancellationToken);

        // Assert
        configuration.Ufw.ShouldBeNull();
    }

    [WindowsFact]
    public async Task A_configuration_that_another_account_can_change_is_not_trusted()
    {
        // Arrange
        using var root = ConfiguredRoot.Create("""{ "version": 1 }""");
        FileInfo file = new(Path.Join(root.Path, WorkstationConfiguration.RelativePath));
        var security = file.GetAccessControl();
        security.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.WorldSid, null), FileSystemRights.Write, AccessControlType.Allow));
        file.SetAccessControl(security);
        Func<Task> read = async () => await WorkstationConfiguration.ReadTrusted(root.Path, TestContext.Current.CancellationToken);

        // Act
        var exception = await read.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldContain("must be a file that only the account, administrators, and the system can change.", StringComparison.Ordinal);
    }
}
