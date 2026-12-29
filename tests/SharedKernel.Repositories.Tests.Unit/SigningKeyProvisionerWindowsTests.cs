using System.Runtime.Versioning;
using System.Security.AccessControl;
using SharedKernel.Processes;

namespace SharedKernel.Repositories.Tests.Unit;

/// <summary>Tests the access control lists that the signing key of an agent needs on Windows.</summary>
[SupportedOSPlatform("windows")]
public sealed class SigningKeyProvisionerWindowsTests
{
    [WindowsFact]
    public async Task A_new_key_gives_no_other_account_access_and_a_repeated_run_keeps_it()
    {
        // Arrange
        using var directory = new SigningKeyDirectory();
        var key = directory.At("keys/agent");

        // Act
        var created = await SigningKeyDirectory.Create(key, "agent@example.invalid");
        var original = await SigningKeyDirectory.Read(key);
        var repeated = await SigningKeyDirectory.Create(key, "another-comment");

        // Assert
        created.ShouldSucceedQuietly();
        repeated.ShouldSucceedQuietly();
        var current = await SigningKeyDirectory.Read(key);
        current.ShouldBe(original);
        var publicKey = await SigningKeyDirectory.Read(key + ".pub");
        publicKey.ShouldEndWith(" agent@example.invalid\n", StringComparison.Ordinal);
        SigningKeyAccessRules.OtherAccounts(new FileInfo(key).GetAccessControl()).ShouldBeEmpty();
        SigningKeyDirectory.Names(key).ShouldBe(["agent", "agent.pub"], "No staging directory is left.");
    }

    [WindowsFact]
    public async Task A_key_that_another_account_can_read_is_refused()
    {
        // Arrange
        using var directory = new SigningKeyDirectory();
        var key = directory.At("agent");
        await SigningKeyDirectory.Create(key);
        FileInfo file = new(key);
        var security = file.GetAccessControl();
        security.AddAccessRule(new FileSystemAccessRule(SigningKeyAccessRules.Everyone, FileSystemRights.Read, AccessControlType.Allow));
        file.SetAccessControl(security);

        // Act
        var run = await SigningKeyDirectory.Create(key);

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "only your account");
    }

    [WindowsFact]
    public async Task A_directory_that_another_account_can_change_holds_no_key()
    {
        // Arrange
        using var directory = new SigningKeyDirectory();
        DirectoryInfo keys = new(directory.At("keys"));
        keys.Create();
        var security = keys.GetAccessControl();
        security.AddAccessRule(new FileSystemAccessRule(SigningKeyAccessRules.Everyone, FileSystemRights.Modify, AccessControlType.Allow));
        keys.SetAccessControl(security);

        // Act
        var run = await SigningKeyDirectory.Create(directory.At("keys/agent"));

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "can change");
        directory.At("keys/agent").ShouldNotExistAsFile();
    }
}
