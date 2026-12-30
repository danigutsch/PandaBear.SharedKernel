using System.Runtime.Versioning;

namespace SharedKernel.GitHubApp.Tool.Tests.Component;

/// <summary>Tests what the commands require of the access control lists on Windows.</summary>
[Trait(TestTraitNames.CapabilityName, "GitHubApp")]
[SupportedOSPlatform("windows")]
public sealed class WindowsAccessCommandTests
{
    [WindowsFact]
    public async Task A_token_file_is_written_to_a_new_directory_that_no_other_account_can_enter()
    {
        // Arrange
        using var tool = new ToolHarness();
        tool.Install();

        // Act
        var written = await tool.Run("token", "--directory", tool.Credentials, "--config", tool.WriteSettings());
        File.SetLastWriteTimeUtc(tool.TokenFile, ToolHarness.Now.UtcDateTime);
        var status = await tool.Run("status", "--token-file", tool.TokenFile);

        // Assert
        written.ExitCode.ShouldBe(0, written.Error);
        status.ExitCode.ShouldBe(0, status.Output);
        new FileInfo(tool.TokenFile).Directory!.GetAccessControl().AreAccessRulesProtected.ShouldBeTrue();
    }

    [WindowsFact]
    public async Task A_directory_that_another_account_can_read_gets_no_token()
    {
        // Arrange
        using var tool = new ToolHarness();
        tool.Install();
        SharedAccess.Allow(Directory.CreateDirectory(Path.GetDirectoryName(tool.TokenFile)!));

        // Act
        var result = await tool.Run("token", "--directory", tool.Credentials, "--config", tool.WriteSettings());

        // Assert
        result.ExitCode.ShouldBe(78, result.Error);
        result.Error.ShouldContain("its directory lets another account in", StringComparison.Ordinal);
        File.Exists(tool.TokenFile).ShouldBeFalse();
        tool.GitHub.Handler.Requests.ShouldBeEmpty();
    }

    [WindowsFact]
    public async Task Status_reports_a_token_file_and_a_directory_that_another_account_can_read()
    {
        // Arrange
        using var tool = new ToolHarness();
        tool.Install();
        await tool.Run("token", "--directory", tool.Credentials, "--config", tool.WriteSettings());
        FileInfo file = new(tool.TokenFile);
        SharedAccess.Allow(file.Directory!);
        SharedAccess.Allow(file);

        // Act
        var result = await tool.Run("status", "--token-file", tool.TokenFile);

        // Assert
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("token directory: lets another account in", StringComparison.Ordinal);
        result.Output.ShouldContain("token file: lets another account in", StringComparison.Ordinal);
        result.Output.ShouldNotContain(FakeGitHub.Secret, StringComparison.Ordinal);
    }

    [WindowsFact]
    public async Task A_credential_directory_that_another_account_can_read_is_refused()
    {
        // Arrange
        using var tool = new ToolHarness();
        tool.Install();
        SharedAccess.Allow(new DirectoryInfo(tool.Credentials));

        // Act
        var result = await tool.Run("token", "--directory", tool.Credentials, "--permissions", "contents=read", "--repository", "r");

        // Assert
        result.ExitCode.ShouldBe(78, result.Error);
        result.Output.ShouldBeEmpty();
        tool.GitHub.Handler.Requests.ShouldBeEmpty();
        result.Error.ShouldContain("lets another account in", StringComparison.Ordinal);
    }

    [WindowsFact]
    public async Task A_credential_directory_whose_access_control_list_cannot_be_read_is_refused()
    {
        // Arrange
        using var tool = new ToolHarness();
        tool.Install();
        SharedAccess.HideList(new DirectoryInfo(tool.Credentials));

        // Act
        var result = await tool.Run("token", "--directory", tool.Credentials, "--permissions", "contents=read", "--repository", "r");

        // Assert
        result.ExitCode.ShouldBe(78, result.Error);
        result.Error.ShouldBe($"The directory '{tool.Credentials}' is refused: its access control list cannot be read.\n");
        tool.GitHub.Handler.Requests.ShouldBeEmpty();
    }
}
