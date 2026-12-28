using System.Net;
using System.Runtime.Versioning;

namespace SharedKernel.GitHubApp.Tool.Tests.Component;

/// <summary>Tests what the commands that read the credential files, and <c>status</c>, say about a credential directory that <c>init</c> refuses.</summary>
[Trait(TestTraitNames.CapabilityName, "GitHubApp")]
[UnsupportedOSPlatform("windows")]
public sealed class CredentialDirectoryTests
{
    private const string Advice = "The command goes on. Run status --directory on it for every problem.\n";

    [UnixTheory]
    [InlineData("token")]
    [InlineData("publish")]
    [InlineData("merge")]
    [InlineData("verify-live")]
    public async Task A_directory_that_lets_the_group_in_is_a_warning_and_the_command_succeeds(string command)
    {
        // Arrange
        using var scenario = await CredentialDirectoryScenario.Create();
        scenario.LetTheGroupIn();
        var clean = await CredentialDirectoryScenario.Run(scenario.Clean, command);

        // Act
        var result = await CredentialDirectoryScenario.Run(scenario.Tool, command);

        // Assert
        result.ExitCode.ShouldBe(0, result.Error);
        result.Output.ShouldBe(clean.Output);
        result.Error.ShouldBe($"warning: the credential directory '{scenario.Tool.Credentials}' has mode 0750, which lets group or others in. {Advice}");
    }

    [SymbolicLinkTheory]
    [InlineData("token")]
    [InlineData("publish")]
    [InlineData("merge")]
    [InlineData("verify-live")]
    public async Task A_directory_below_a_symbolic_link_is_a_warning_and_the_command_succeeds(string command)
    {
        // Arrange
        using var scenario = await CredentialDirectoryScenario.Create();
        var link = scenario.LinkTheParent();
        var clean = await CredentialDirectoryScenario.Run(scenario.Clean, command);

        // Act
        var result = await CredentialDirectoryScenario.Run(scenario.Tool, command);

        // Assert
        result.ExitCode.ShouldBe(0, result.Error);
        result.Output.ShouldBe(clean.Output);
        result.Error.ShouldBe($"warning: the credential directory '{scenario.Tool.Credentials}' is reached through the symbolic link '{link}'. {Advice}");
    }

    [SymbolicLinkTheory]
    [InlineData("token")]
    [InlineData("publish")]
    [InlineData("merge")]
    [InlineData("verify-live")]
    public async Task A_directory_that_is_a_symbolic_link_is_a_warning_and_the_command_succeeds(string command)
    {
        // Arrange
        using var scenario = await CredentialDirectoryScenario.Create();
        scenario.LinkTheDirectory();
        var clean = await CredentialDirectoryScenario.Run(scenario.Clean, command);

        // Act
        var result = await CredentialDirectoryScenario.Run(scenario.Tool, command);

        // Assert
        result.ExitCode.ShouldBe(0, result.Error);
        result.Output.ShouldBe(clean.Output);
        result.Error.ShouldBe($"warning: the credential directory '{scenario.Tool.Credentials}' is a symbolic link. {Advice}");
    }

    [SymbolicLinkFact]
    public async Task Two_problems_are_one_warning_line()
    {
        // Arrange
        using var scenario = await CredentialDirectoryScenario.Create();
        scenario.LetTheGroupIn();
        var link = scenario.LinkTheParent();

        // Act
        var result = await CredentialDirectoryScenario.Run(scenario.Tool, "token");

        // Assert
        result.Output.ShouldBe(FakeGitHub.Secret + "\n");
        result.Error.ShouldBe($"warning: the credential directory '{scenario.Tool.Credentials}' is reached through the symbolic link '{link}' and has mode 0750, which lets group or others in. {Advice}");
    }

    [UnixTheory]
    [InlineData("token")]
    [InlineData("publish")]
    [InlineData("merge")]
    [InlineData("verify-live")]
    public async Task An_owner_only_directory_gives_no_warning(string command)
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
    public async Task A_run_that_reads_no_credential_file_gives_no_warning(string command)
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

        // Act
        var token = await CredentialDirectoryScenario.Run(tool, "token");
        var status = await tool.Run("status", "--directory", tool.Credentials);

        // Assert
        token.ExitCode.ShouldBe(0, token.Error);
        token.Output.ShouldBe(FakeGitHub.Secret + "\n");
        token.Error.Split('\n', StringSplitOptions.RemoveEmptyEntries).Where(static line => !line.StartsWith("warning: ", StringComparison.Ordinal)).ShouldBeEmpty();
        status.ExitCode.ShouldNotBe(78, "The temporary path may cross a link, which is a problem with exit code 1, but the unknown home directory is no error.");
        status.Error.ShouldBeEmpty();
    }

    [AccessDenialFact]
    public async Task A_directory_that_cannot_be_checked_is_a_warning_and_the_command_keeps_its_exit_code()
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
        result.Error.ShouldContain($"warning: the credential directory '{tool.Credentials}' could not be checked (", StringComparison.Ordinal);
        result.Error.ShouldContain("github-app.json' does not exist.\n", StringComparison.Ordinal);
    }

    [UnixFact]
    public async Task A_warning_that_cannot_be_written_does_not_change_the_outcome()
    {
        // Arrange
        using var scenario = await CredentialDirectoryScenario.Create();
        scenario.LetTheGroupIn();
        await using var error = new FailingErrorWriter();
        scenario.Tool.ErrorWriter = error;

        // Act
        var result = await CredentialDirectoryScenario.Run(scenario.Tool, "token");

        // Assert
        result.ExitCode.ShouldBe(0);
        result.Output.ShouldBe(FakeGitHub.Secret + "\n");
        error.Attempts.ShouldBe(1);
    }

    [UnixFact]
    public async Task A_missing_directory_gives_no_warning_and_the_exit_code_of_missing_credentials()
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
    public async Task A_refused_mint_keeps_its_exit_code_and_its_failure_line_after_the_warning()
    {
        // Arrange
        using var scenario = await CredentialDirectoryScenario.Create();
        scenario.LetTheGroupIn();
        scenario.Tool.GitHub.TokenStatus = HttpStatusCode.Forbidden;
        scenario.Clean.GitHub.TokenStatus = HttpStatusCode.Forbidden;
        var clean = await CredentialDirectoryScenario.Run(scenario.Clean, "token");

        // Act
        var result = await CredentialDirectoryScenario.Run(scenario.Tool, "token");

        // Assert
        result.ExitCode.ShouldBe(77, result.Error);
        result.Output.ShouldBeEmpty();
        clean.Error.ShouldContain("HTTP 403", StringComparison.Ordinal);
        result.Error.ShouldBe($"warning: the credential directory '{scenario.Tool.Credentials}' has mode 0750, which lets group or others in. {Advice}{clean.Error}");
    }

    [SymbolicLinkFact]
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
