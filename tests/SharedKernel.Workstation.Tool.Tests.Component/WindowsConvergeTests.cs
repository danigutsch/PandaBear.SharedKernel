using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;
using SharedKernel.Packages;
using SharedKernel.Secrets;

namespace SharedKernel.Workstation.Tool.Tests.Component;

/// <summary>Tests which documents, rules, and package files <c>converge</c> trusts with the access control lists of a real Windows.</summary>
[Trait(TestTraitNames.CapabilityName, "WorkstationCommands")]
[SupportedOSPlatform("windows")]
public sealed class WindowsConvergeTests : IDisposable
{
    private const string OnlyTheAccount = "that only the account, administrators, and the system can change.";
    private const string SettingsDirectory = ".config";
    private const string DocumentDirectory = "hosts";

    private readonly WindowsConvergeScenario _host = new();

    /// <inheritdoc />
    public void Dispose() => _host.Dispose();

    [WindowsFact]
    public async Task Files_with_the_access_control_lists_of_the_profile_are_accepted_and_delivered()
    {
        // Act
        var plan = await _host.Run("plan");
        var apply = await _host.Run("apply");

        // Assert
        plan.ExitCode.ShouldBe(ToolExitCodes.Failed, plan.Error);
        plan.Output.ShouldContain("converge: private-files: not compared, needs the document", StringComparison.Ordinal);
        apply.ExitCode.ShouldBe(0, apply.Error);
        var content = await File.ReadAllTextAsync(_host.Delivered, TestContext.Current.CancellationToken);
        content.ShouldBe(EncryptedDocuments.Secret);
    }

    [WindowsTheory]
    [InlineData(EncryptedDocuments.Hosts, FileSystemRights.Write)]
    [InlineData(EncryptedDocuments.Hosts, FileSystemRights.Delete)]
    [InlineData(EncryptedDocuments.Hosts, FileSystemRights.ChangePermissions)]
    [InlineData(SecretsConfigurationFile.RelativePath, FileSystemRights.Write)]
    [InlineData(SecretsConfigurationFile.RelativePath, FileSystemRights.Delete)]
    [InlineData(SecretsConfigurationFile.RelativePath, FileSystemRights.ChangePermissions)]
    [InlineData(ExternalsConfiguration.RelativePath, FileSystemRights.Write)]
    [InlineData(ExternalsConfiguration.RelativePath, FileSystemRights.Delete)]
    [InlineData(ExternalsConfiguration.RelativePath, FileSystemRights.ChangePermissions)]
    [InlineData(PackagesConfiguration.RelativePath, FileSystemRights.Write)]
    [InlineData(PackagesConfiguration.RelativePath, FileSystemRights.Delete)]
    [InlineData(PackagesConfiguration.RelativePath, FileSystemRights.ChangePermissions)]
    public async Task A_file_that_another_account_can_change_stops_the_run(string path, FileSystemRights rights)
    {
        // Arrange
        _host.AddToFile(path, WellKnownSidType.AuthenticatedUserSid, rights, AccessControlType.Allow);

        // Act
        var plan = await _host.Run("plan");
        var apply = await _host.Run("apply");

        // Assert
        plan.ShouldFail(ToolExitCodes.NoResult, OnlyTheAccount);
        apply.ShouldFail(ToolExitCodes.NoResult, OnlyTheAccount);
        _host.Harness.Commands.ShouldBeEmpty();
        _host.Documents.Sops.Files.ShouldBeEmpty();
        _host.Delivered.ShouldNotExistAsFile();
    }

    [WindowsTheory]
    [InlineData("", FileSystemRights.Write)]
    [InlineData("", FileSystemRights.Delete)]
    [InlineData("", FileSystemRights.ChangePermissions)]
    [InlineData(SettingsDirectory, FileSystemRights.Write)]
    [InlineData(SettingsDirectory, FileSystemRights.Delete)]
    [InlineData(SettingsDirectory, FileSystemRights.ChangePermissions)]
    [InlineData(DocumentDirectory, FileSystemRights.Write)]
    [InlineData(DocumentDirectory, FileSystemRights.Delete)]
    [InlineData(DocumentDirectory, FileSystemRights.ChangePermissions)]
    public async Task A_directory_that_another_account_can_change_stops_the_run(string path, FileSystemRights rights)
    {
        // Arrange
        _host.AddToDirectory(path, rights);

        // Act
        var plan = await _host.Run("plan");
        var apply = await _host.Run("apply");

        // Assert
        plan.ShouldFail(ToolExitCodes.NoResult, OnlyTheAccount);
        apply.ShouldFail(ToolExitCodes.NoResult, OnlyTheAccount);
        _host.Harness.Commands.ShouldBeEmpty();
        _host.Documents.Sops.Files.ShouldBeEmpty();
        _host.Delivered.ShouldNotExistAsFile();
    }

    [WindowsFact]
    public async Task Entries_that_let_no_other_account_change_a_file_are_accepted()
    {
        // Arrange
        _host.AddToFile(EncryptedDocuments.Hosts, WellKnownSidType.AuthenticatedUserSid, FileSystemRights.Read, AccessControlType.Allow);
        _host.AddToFile(SecretsConfigurationFile.RelativePath, WellKnownSidType.BuiltinGuestsSid, FileSystemRights.Write, AccessControlType.Deny);

        // WHY: Windows copies an inheritable entry to what the directory already has. The directory has only files, which take no entry for directories.
        _host.AddToDirectory(DocumentDirectory, FileSystemRights.Write, InheritanceFlags.ContainerInherit, PropagationFlags.InheritOnly);

        // Act
        var run = await _host.Run("apply");

        // Assert
        run.ExitCode.ShouldBe(0, run.Error);
        _host.Delivered.ShouldExistAsFile();
    }

    [WindowsLinkFact]
    public async Task A_document_that_is_a_link_is_refused()
    {
        // Arrange
        _host.LinkDocument();

        // Act
        var run = await _host.Run("apply");

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, EncryptedDocuments.Hosts);
        _host.Documents.Sops.Files.ShouldBeEmpty();
        _host.Delivered.ShouldNotExistAsFile();
    }

    [WindowsFact]
    public async Task A_document_below_a_junction_is_refused()
    {
        // Arrange
        await _host.JoinDirectory();

        // Act
        var run = await _host.Run("apply");

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, EncryptedDocuments.Hosts);
        _host.Documents.Sops.Files.ShouldBeEmpty();
        _host.Delivered.ShouldNotExistAsFile();
    }

    [WindowsTheory]
    [InlineData(EncryptedDocuments.Hosts)]
    [InlineData(SecretsConfigurationFile.RelativePath)]
    public async Task A_missing_file_is_named(string path)
    {
        // Arrange
        File.Delete(_host.PathOf(path));

        // Act
        var run = await _host.Run("apply");

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, path);
        run.Error.ShouldContain("does not exist", StringComparison.Ordinal);
        _host.Documents.Sops.Files.ShouldBeEmpty();
    }

    [WindowsTheory]
    [InlineData(EncryptedDocuments.Hosts)]
    [InlineData(SecretsConfigurationFile.RelativePath)]
    [InlineData(ExternalsConfiguration.RelativePath)]
    [InlineData(PackagesConfiguration.RelativePath)]
    public async Task A_file_that_another_program_can_write_at_the_moment_is_named(string path)
    {
        // Arrange
        await using FileStream writer = new(_host.PathOf(path), FileMode.Open, FileAccess.Write, FileShare.ReadWrite);

        // Act
        var run = await _host.Run("apply");

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, Path.GetFileName(path));
        _host.Documents.Sops.Files.ShouldBeEmpty();
        _host.Delivered.ShouldNotExistAsFile();
    }

    [WindowsFact]
    public async Task An_identity_file_that_other_users_can_read_is_refused()
    {
        // Arrange
        _host.AddToFile("identity.txt", WellKnownSidType.BuiltinUsersSid, FileSystemRights.Read, AccessControlType.Allow);

        // Act
        var run = await _host.Run("apply");

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "--identity: ");
        run.Error.ShouldContain("must give only your account, administrators, and the system access", StringComparison.Ordinal);
        run.Error.ShouldNotContain(EncryptedDocuments.IdentityText, StringComparison.Ordinal);
        _host.Documents.Sops.Files.ShouldBeEmpty();
        _host.Delivered.ShouldNotExistAsFile();
    }

    [WindowsFact]
    public async Task A_vault_item_delivers_the_identity_of_git_to_an_empty_home()
    {
        // Arrange
        _host.UseVault("""{ "git": { "name": "Example", "email": "example@example.invalid" } }""");

        // Act
        var apply = await _host.Harness.Run("converge", "apply");
        var plan = await _host.Harness.Run("converge", "plan");

        // Assert
        apply.ShouldSucceedQuietly();
        var identity = await File.ReadAllTextAsync(_host.PathOf("new/git/identity"), TestContext.Current.CancellationToken);
        identity.ShouldContain("example@example.invalid", StringComparison.Ordinal);
        identity.ShouldContain("~/.ssh/example.pub", StringComparison.Ordinal);
        plan.ExitCode.ShouldBe(ToolExitCodes.Success, plan.Error);
    }
}
