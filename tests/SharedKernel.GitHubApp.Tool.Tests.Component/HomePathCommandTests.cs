using System.Runtime.Versioning;

namespace SharedKernel.GitHubApp.Tool.Tests.Component;

/// <summary>Tests that a path option reads <c>~</c> as the home directory when the shell left it in place, as it does in <c>--directory=~/x</c>.</summary>
[Trait(TestTraitNames.CapabilityName, "GitHubApp")]
[UnsupportedOSPlatform("windows")]
public sealed class HomePathCommandTests
{
    [UnixFact]
    public async Task Init_writes_below_the_home_directory_and_not_below_the_working_directory()
    {
        // Arrange
        using var tool = new ToolHarness();
        File.Move(tool.WriteKey(), Path.Combine(tool.Home, "k.pem"));

        // Act
        var result = await tool.Run("init", "--directory=~/x", "--app-id", "11", "--installation-id", "22", "--private-key=~/k.pem", "--force", "--move");

        // Assert
        result.ExitCode.ShouldBe(0, result.Error);
        Path.Combine(tool.Home, "x", "github-app.pem").ShouldExistAsFile();
        Path.Combine(tool.Home, "k.pem").ShouldNotExistAsFile();
        Directory.GetFileSystemEntries(tool.WorkingDirectory).ShouldBeEmpty();
    }

    [UnixTheory]
    [InlineData("~/x", "x")]
    [InlineData("~", "")]
    public async Task Status_reads_the_directory_below_the_home_directory(string directory, string expected)
    {
        // Arrange
        using var tool = new ToolHarness();
        new CredentialFiles(Path.Combine(tool.Home, expected)).Install(new AppCredentials(11, 22), TestKeys.PrivatePem, overwrite: false);

        // Act
        var result = await tool.Run("status", "--directory=" + directory);

        // Assert
        result.ExitCode.ShouldBe(0, result.Output + result.Error);
        Directory.GetFileSystemEntries(tool.WorkingDirectory).ShouldBeEmpty();
    }

    [UnixTheory]
    [InlineData("init", "--directory=~other/x", "--app-id", "11", "--installation-id", "22", "--private-key", "downloaded.pem", "--force", "--move")]
    [InlineData("status", "--directory=~other")]
    [InlineData("status", "--token-file=~other/token")]
    public async Task The_home_directory_of_another_account_is_refused(params string[] arguments)
    {
        // Arrange
        using var tool = new ToolHarness();
        var key = tool.WriteKey();

        // Act
        var result = await tool.Run(arguments);

        // Assert
        result.ExitCode.ShouldBe(78, result.Error);
        result.Error.ShouldContain("~/", StringComparison.Ordinal);
        Directory.GetFileSystemEntries(tool.WorkingDirectory).ShouldHaveSingleItem().ShouldBe(key);
    }

    [UnixFact]
    public async Task Status_judges_a_token_file_below_the_home_directory()
    {
        // Arrange
        using var tool = new ToolHarness();
        tool.WriteHomeToken(ToolHarness.Now);

        // Act
        var result = await tool.Run("status", "--token-file=~/.cache/github-app/token", "--max-age=40m");

        // Assert
        result.ExitCode.ShouldBe(0, result.Output + result.Error);
    }

    [UnixFact]
    public async Task Token_writes_its_output_below_the_home_directory()
    {
        // Arrange
        using var tool = new ToolHarness();
        tool.Install();

        // Act
        var result = await tool.Run("token", "--directory=~/.local/share/github-app", "--permissions", "contents=read", "--all-repositories", "--output=~/t");

        // Assert
        result.ExitCode.ShouldBe(0, result.Error);
        Path.Combine(tool.Home, "t").ShouldExistAsFile();
    }

    [UnixFact]
    public async Task Token_refuses_a_token_file_under_a_refused_directory_below_the_home_directory()
    {
        // Arrange
        using var tool = new ToolHarness();
        tool.Install();
        tool.WriteSettings();

        // Act
        var result = await tool.Run("token", "--directory", tool.Credentials, "--config=~/token-settings.json", "--refuse-under=~/.cache");

        // Assert
        result.ExitCode.ShouldBe(78, result.Error);
        result.Error.ShouldContain("must not be under", StringComparison.Ordinal);
        tool.GitHub.Handler.Requests.ShouldBeEmpty();
    }
}
