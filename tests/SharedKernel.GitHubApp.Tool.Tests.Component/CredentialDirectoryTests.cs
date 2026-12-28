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
        status.ExitCode.ShouldBe(0, status.Output + status.Error);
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
