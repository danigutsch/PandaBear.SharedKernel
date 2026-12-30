using System.Runtime.Versioning;
using SharedKernel.IO;

namespace SharedKernel.GitHubApp.Tool.Tests.Component;

/// <summary>Tests what the commands that read the credential files, and <c>status</c>, say about a credential directory that <c>init</c> refuses.</summary>
[Trait(TestTraitNames.CapabilityName, "GitHubApp")]
[UnsupportedOSPlatform("windows")]
public sealed class CredentialDirectoryTests
{
    [UnixTheory]
    [InlineData("token")]
    [InlineData("publish")]
    [InlineData("merge")]
    [InlineData("verify-live")]
    public async Task A_directory_that_lets_the_group_in_is_refused(string command)
    {
        // Arrange
        using var scenario = await CredentialDirectoryScenario.Create();
        scenario.LetTheGroupIn();

        // Act
        var result = await CredentialDirectoryScenario.Run(scenario.Tool, command);

        // Assert
        result.ExitCode.ShouldBe(78, result.Error);
        result.Output.ShouldNotContain(FakeGitHub.Secret, StringComparison.Ordinal);
        scenario.Tool.GitHub.Handler.Requests.ShouldBeEmpty();
        result.Error.ShouldBe($"The directory '{scenario.Tool.Credentials}' is refused: it has mode 0750, which lets group or others in; expected mode 0700.\n");
    }

    [SymbolicLinkTheory]
    [InlineData("token")]
    [InlineData("publish")]
    [InlineData("merge")]
    [InlineData("verify-live")]
    public async Task A_directory_below_a_symbolic_link_is_refused(string command)
    {
        // Arrange
        using var scenario = await CredentialDirectoryScenario.Create();
        var link = scenario.LinkTheParent();

        // Act
        var result = await CredentialDirectoryScenario.Run(scenario.Tool, command);

        // Assert
        result.ExitCode.ShouldBe(78, result.Error);
        result.Output.ShouldNotContain(FakeGitHub.Secret, StringComparison.Ordinal);
        scenario.Tool.GitHub.Handler.Requests.ShouldBeEmpty();
        result.Error.ShouldBe($"The directory '{scenario.Tool.Credentials}' is refused: it is reached through the symbolic link '{link}'. Name the directory that it leads to.\n");
    }

    [SymbolicLinkTheory]
    [InlineData("token")]
    [InlineData("publish")]
    [InlineData("merge")]
    [InlineData("verify-live")]
    public async Task A_directory_that_is_a_symbolic_link_is_refused(string command)
    {
        // Arrange
        using var scenario = await CredentialDirectoryScenario.Create();
        scenario.LinkTheDirectory();

        // Act
        var result = await CredentialDirectoryScenario.Run(scenario.Tool, command);

        // Assert
        result.ExitCode.ShouldBe(78, result.Error);
        result.Output.ShouldNotContain(FakeGitHub.Secret, StringComparison.Ordinal);
        scenario.Tool.GitHub.Handler.Requests.ShouldBeEmpty();
        result.Error.ShouldBe($"The directory '{scenario.Tool.Credentials}' is refused: it is a symbolic link. Name the directory that it leads to.\n");
    }

    [UnixTheory]
    [InlineData("token")]
    [InlineData("publish")]
    [InlineData("merge")]
    [InlineData("verify-live")]
    public async Task An_owner_only_directory_is_read(string command)
    {
        // Arrange
        using var scenario = await CredentialDirectoryScenario.Create();

        // Act
        var result = await CredentialDirectoryScenario.Run(scenario.Clean, command);

        // Assert
        result.ExitCode.ShouldBe(0, result.Error);
        result.Error.ShouldBeEmpty();
    }

    [UnixTheory]
    [InlineData("publish")]
    [InlineData("merge")]
    [InlineData("verify-live")]
    public async Task A_run_that_reads_no_credential_file_does_not_judge_the_directory(string command)
    {
        // Arrange
        using var scenario = await CredentialDirectoryScenario.Create();
        scenario.LetTheGroupIn();
        var arguments = CredentialDirectoryScenario.CommandLine(command);

        // Act
        var preview = await scenario.Tool.Run([.. arguments, "--directory", scenario.Tool.Credentials]);
        var withTokenFile = await scenario.Tool.Run([.. arguments, "--token-file", scenario.TokenFile, "--force"]);

        // Assert
        preview.ExitCode.ShouldBe(0, preview.Error);
        preview.Error.ShouldBeEmpty();
        withTokenFile.ExitCode.ShouldBe(0, withTokenFile.Error);
        withTokenFile.Error.ShouldBeEmpty();
    }

    [UnixFact]
    public async Task An_unknown_home_directory_does_not_stop_the_check()
    {
        // Arrange
        using var tool = new ToolHarness { ToldHome = "" };
        tool.Install();
        var directory = FilePaths.ResolveLinks(tool.Credentials);

        // Act
        var token = await tool.Run([.. CredentialDirectoryScenario.CommandLine("token"), "--directory", directory]);
        var status = await tool.Run("status", "--directory", directory);

        // Assert
        token.ExitCode.ShouldBe(0, token.Error);
        token.Output.ShouldBe(FakeGitHub.Secret + "\n");
        status.ExitCode.ShouldBe(0, status.Output);
        status.Error.ShouldBeEmpty();
    }

    [AccessDenialFact]
    public async Task A_directory_that_cannot_be_entered_has_the_exit_code_of_missing_credentials()
    {
        // Arrange
        using var tool = new ToolHarness();
        tool.Install();
        using var closed = new ClosedDirectory(Path.GetDirectoryName(tool.Credentials)!);

        // Act
        var result = await CredentialDirectoryScenario.Run(tool, "token");

        // Assert
        result.ExitCode.ShouldBe(66, result.Error);
        result.Output.ShouldBeEmpty();
        result.Error.ShouldContain("github-app.json' does not exist.\n", StringComparison.Ordinal);
    }

    [UnixFact]
    public async Task A_missing_directory_has_the_exit_code_of_missing_credentials()
    {
        // Arrange
        using var tool = new ToolHarness();

        // Act
        var result = await CredentialDirectoryScenario.Run(tool, "token");

        // Assert
        result.ExitCode.ShouldBe(66, result.Error);
        result.Error.ShouldBe($"The settings file '{Path.Combine(tool.Credentials, "github-app.json")}' does not exist.\n");
    }

    [UnixFact]
    public async Task Status_reports_a_symbolic_link_above_the_directory()
    {
        // Arrange
        using var scenario = await CredentialDirectoryScenario.Create();
        var link = scenario.LinkTheParent();

        // Act
        var result = await scenario.Tool.Run("status", "--directory", scenario.Tool.Credentials);

        // Assert
        result.ExitCode.ShouldBe(1, result.Error);
        result.Output.ShouldContain($"problem: directory: '{scenario.Tool.Credentials}' is reached through the symbolic link '{link}'; name the directory that it leads to\n", StringComparison.Ordinal);
        result.Output.ShouldContain("ok: directory: mode 0700\n", StringComparison.Ordinal);
    }

    [SymbolicLinkTheory]
    [InlineData("")]
    [InlineData("/")]
    public async Task Status_reports_a_directory_that_is_a_symbolic_link_once(string suffix)
    {
        // Arrange
        using var scenario = await CredentialDirectoryScenario.Create();
        scenario.LinkTheDirectory();

        // Act
        var result = await scenario.Tool.Run("status", "--directory", scenario.Tool.Credentials + suffix);

        // Assert
        result.ExitCode.ShouldBe(1, result.Error);
        result.Output.Split('\n').Where(static line => line.Contains("symbolic link", StringComparison.Ordinal)).ShouldHaveSingleItem();
    }
}
