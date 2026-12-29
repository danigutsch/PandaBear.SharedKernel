using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;

namespace SharedKernel.GitHubApp.Tests.Unit;

/// <summary>Tests the access control lists that the credential files need on Windows.</summary>
[Trait(TestTraitNames.CapabilityName, "GitHubApp")]
[SupportedOSPlatform("windows")]
public sealed class WindowsCredentialAccessTests
{
    [WindowsFact]
    public void A_new_credential_directory_is_reported_as_closed_to_other_accounts()
    {
        // Arrange
        using var root = new TemporaryDirectory();
        var files = new CredentialFiles(Path.Combine(root.Path, "a", "b"));

        // Act
        files.Install(new AppCredentials(12, 34), TestKeys.PrivatePem, overwrite: false);
        var findings = files.Inspect();

        // Assert
        findings.ShouldAllSatisfy(static finding => finding.IsProblem.ShouldBeFalse(finding.Message));
        new DirectoryInfo(files.Directory).GetAccessControl().AreAccessRulesProtected.ShouldBeTrue();
    }

    [WindowsFact]
    public void A_credential_directory_that_another_account_can_read_is_refused()
    {
        // Arrange
        using var root = new TemporaryDirectory();
        DirectoryInfo directory = new(Path.Combine(root.Path, "shared"));
        directory.Create();
        var security = directory.GetAccessControl();
        security.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.WorldSid, null), FileSystemRights.Read, AccessControlType.Allow));
        directory.SetAccessControl(security);
        var files = new CredentialFiles(directory.FullName);

        // Act
        Action install = () => files.Install(new AppCredentials(12, 34), TestKeys.PrivatePem, overwrite: false);
        var refused = install.ShouldThrow<GitHubAppException>();

        // Assert
        refused.Message.ShouldContain("lets another account in", StringComparison.Ordinal);
        File.Exists(files.KeyPath).ShouldBeFalse();
    }

    [WindowsFact]
    public void A_token_file_that_another_account_can_read_is_refused()
    {
        // Arrange
        using var root = new TemporaryDirectory();
        FileInfo file = new(Path.Combine(root.Path, "token"));
        File.WriteAllText(file.FullName, "ghs_one\n");
        var security = file.GetAccessControl();
        security.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.WorldSid, null), FileSystemRights.Read, AccessControlType.Allow));
        file.SetAccessControl(security);

        // Act
        Action read = () => TokenFile.Read(file.FullName);
        var refused = read.ShouldThrow<GitHubAppException>();

        // Assert
        refused.Message.ShouldContain("lets another account in", StringComparison.Ordinal);
        refused.Message.ShouldNotContain("ghs_one", StringComparison.Ordinal);
    }
}
