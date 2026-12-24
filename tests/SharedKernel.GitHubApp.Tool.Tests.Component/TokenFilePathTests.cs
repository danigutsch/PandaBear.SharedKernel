using System.Runtime.Versioning;

namespace SharedKernel.GitHubApp.Tool.Tests.Component;

/// <summary>Tests the proof of a written token file and the documented service unit.</summary>
[Trait(TestTraitNames.CapabilityName, "GitHubApp")]
[UnsupportedOSPlatform("windows")]
public sealed class TokenFilePathTests
{
    private const string Token = "ghs_new";

    [UnixFact]
    public void A_written_owner_only_token_file_is_proven()
    {
        // Arrange
        using var home = new TemporaryDirectory();
        var path = Path.Combine(Directory.CreateDirectory(Path.Combine(home.Path, "store")).FullName, "token");
        TokenFile.Write(path, Token);

        // Act
        var proof = Record.Exception(() => TokenFilePath.RequireHolds(path, home.Path, Token));

        // Assert
        proof.ShouldBeNull();
    }

    [UnixTheory]
    [InlineData("ghs_old", UnixFileMode.UserRead | UnixFileMode.UserWrite, "does not hold the token")]
    [InlineData(Token, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead, "wider than 0600")]
    [InlineData(null, UnixFileMode.None, "does not exist")]
    public void A_file_that_is_not_the_new_owner_only_token_fails_the_proof_without_showing_a_token(string? content, UnixFileMode mode, string expected)
    {
        // Arrange
        using var home = new TemporaryDirectory();
        var path = Path.Combine(Directory.CreateDirectory(Path.Combine(home.Path, "store")).FullName, "token");
        if (content is not null)
        {
            TokenFile.Write(path, content);
            File.SetUnixFileMode(path, mode);
        }

        // Act
        Action prove = () => TokenFilePath.RequireHolds(path, home.Path, Token);
        var exception = prove.ShouldThrow<GitHubAppException>();

        // Assert
        exception.Message.ShouldContain(expected, StringComparison.Ordinal);
        exception.Message.ShouldNotContain("ghs_", StringComparison.Ordinal);
        ExitCodes.For(exception.Failure).ShouldNotBe(0);
    }

    [SymbolicLinkFact]
    public void A_token_file_that_a_link_replaced_fails_the_proof()
    {
        // Arrange
        using var home = new TemporaryDirectory();
        var real = Path.Combine(Directory.CreateDirectory(Path.Combine(home.Path, "store")).FullName, "token");
        TokenFile.Write(real, Token);
        var path = Path.Combine(home.Path, "store", "linked");
        File.CreateSymbolicLink(path, real);

        // Act
        Action prove = () => TokenFilePath.RequireHolds(path, home.Path, Token);
        var exception = prove.ShouldThrow<GitHubAppException>();

        // Assert
        exception.Message.ShouldContain("is a symbolic link", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("")]
    [InlineData("relative/home")]
    public void An_unknown_home_directory_refuses_every_token_file(string home)
    {
        // Arrange
        Action resolve = () => TokenFilePath.Resolve("/tmp/github-app/token", home, []);

        // Act
        var exception = resolve.ShouldThrow<GitHubAppException>();

        // Assert
        exception.Failure.ShouldBe(GitHubAppFailure.InvalidInput);
    }

    [UnixFact]
    public async Task The_documented_service_runs_a_command_line_that_the_tool_accepts_and_never_retries_a_failure_that_repeats()
    {
        // Arrange
        using var tool = new ToolHarness();
        tool.Install();
        var readme = DocumentedCommandLines.ReadToolReadme().Split('\n');
        var start = readme.ShouldHaveSingleItem(static line => line.StartsWith("ExecStart=", StringComparison.Ordinal));
        var settings = string.Join('\n', readme.SkipWhile(static line => line != "```json").Skip(1).TakeWhile(static line => line != "```"));
        var arguments = DocumentedCommandLines.Arguments(start[(start.IndexOf("github-app ", StringComparison.Ordinal) + "github-app ".Length)..].Replace("%h", tool.Home, StringComparison.Ordinal));
        Directory.CreateDirectory(Path.Combine(tool.Home, ".config", "github-app"));
        await File.WriteAllTextAsync(Path.Combine(tool.Home, ".config", "github-app", "token.json"), settings, TestContext.Current.CancellationToken);

        // Act
        var result = await tool.Run(arguments);

        // Assert
        result.ExitCode.ShouldBe(0, result.Error);
        tool.TokenFile.ShouldExistAsFile();
        readme.ShouldContain($"RestartPreventExitStatus=1 {ExitCodes.Credentials} {ExitCodes.Refused} {ExitCodes.InvalidInput}");
        readme.ShouldContain("Restart=on-failure");
    }
}
