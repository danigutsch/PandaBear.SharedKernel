using System.Runtime.Versioning;

namespace SharedKernel.GitHubApp.Tool.Tests.Component;

/// <summary>Tests <c>status --token-file</c>: what it reports about a token file from its metadata alone.</summary>
[Trait(TestTraitNames.CapabilityName, "GitHubApp")]
[UnsupportedOSPlatform("windows")]
public sealed class TokenFileStatusCommandTests
{
    private const UnixFileMode OwnerFile = UnixFileMode.UserRead | UnixFileMode.UserWrite;
    private const UnixFileMode OwnerDirectory = OwnerFile | UnixFileMode.UserExecute;

    [UnixFact]
    public async Task A_missing_token_file_is_a_problem()
    {
        // Arrange
        using var tool = new ToolHarness();

        // Act
        var result = await tool.Run("status", "--token-file", tool.TokenFile, "--max-age", "40m");

        // Assert
        result.ExitCode.ShouldBe(1, result.Error);
        result.Output.ShouldContain("does not exist", StringComparison.Ordinal);
        Directory.Exists(tool.Credentials).ShouldBeFalse("with a token file no credential directory is read");
    }

    [UnixTheory]
    [InlineData(39, "40m", 0)]
    [InlineData(41, "40m", 1)]
    [InlineData(41, "2460s", 0)]
    [InlineData(41, "2459s", 1)]
    [InlineData(41, "1h", 0)]
    [InlineData(61, "1h", 1)]
    [InlineData(-1, "40m", 1)]
    public async Task A_token_file_is_fresh_within_the_given_age_and_never_when_written_in_the_future(int minutesAgo, string maxAge, int expected)
    {
        // Arrange
        using var tool = new ToolHarness();
        tool.WriteHomeToken(ToolHarness.Now.AddMinutes(-minutesAgo));

        // Act
        var result = await tool.Run("status", "--token-file", tool.TokenFile, "--max-age", maxAge);

        // Assert
        result.ExitCode.ShouldBe(expected, result.Output + result.Error);
        result.Output.ShouldNotContain(FakeGitHub.Secret, StringComparison.Ordinal);
        result.Error.ShouldBeEmpty();
    }

    [UnixFact]
    public async Task Without_a_maximum_age_an_old_owner_only_token_file_passes()
    {
        // Arrange
        using var tool = new ToolHarness();
        tool.WriteHomeToken(ToolHarness.Now.AddDays(-3));

        // Act
        var result = await tool.Run("status", "--token-file", tool.TokenFile);

        // Assert
        result.ExitCode.ShouldBe(0, result.Output + result.Error);
    }

    [UnixTheory]
    [InlineData(true, "0700")]
    [InlineData(false, "0600")]
    public async Task A_mode_that_lets_others_in_is_a_problem(bool directory, string expected)
    {
        // Arrange
        using var tool = new ToolHarness();
        tool.WriteHomeToken(ToolHarness.Now);
        if (directory)
        {
            File.SetUnixFileMode(Path.GetDirectoryName(tool.TokenFile)!, OwnerDirectory | UnixFileMode.GroupRead | UnixFileMode.GroupExecute);
        }
        else
        {
            File.SetUnixFileMode(tool.TokenFile, OwnerFile | UnixFileMode.OtherRead);
        }

        // Act
        var result = await tool.Run("status", "--token-file", tool.TokenFile, "--max-age", "40m");

        // Assert
        result.ExitCode.ShouldBe(1, result.Output + result.Error);
        result.Output.ShouldContain(expected, StringComparison.Ordinal);
        result.Output.ShouldNotContain(FakeGitHub.Secret, StringComparison.Ordinal);
    }

    [SymbolicLinkTheory]
    [InlineData(".cache", "elsewhere")]
    [InlineData(".cache/github-app", "elsewhere/github-app")]
    [InlineData(".cache/github-app/token", "elsewhere/github-app/token")]
    public async Task A_symbolic_link_in_the_token_path_is_a_problem(string link, string target)
    {
        // Arrange
        using var tool = new ToolHarness();
        tool.WriteHomeToken(ToolHarness.Now);
        Directory.Move(Path.Combine(tool.Home, ".cache"), Path.Combine(tool.Home, "elsewhere"));
        Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(tool.Home, link))!);
        File.CreateSymbolicLink(Path.Combine(tool.Home, link), Path.Combine(tool.Home, target));

        // Act
        var result = await tool.Run("status", "--token-file", tool.TokenFile, "--max-age", "40m");

        // Assert
        result.ExitCode.ShouldBe(1, result.Output + result.Error);
        result.Output.ShouldContain(Path.Combine(tool.Home, link) + "' is a symbolic link", StringComparison.Ordinal);
    }

    [UnixFact]
    public async Task The_token_file_is_judged_without_being_opened()
    {
        // Arrange
        using var tool = new ToolHarness();
        tool.WriteHomeToken(ToolHarness.Now);
        File.SetUnixFileMode(tool.TokenFile, UnixFileMode.None);

        // Act
        var result = await tool.Run("status", "--token-file", tool.TokenFile, "--max-age", "40m");

        // Assert
        result.ExitCode.ShouldBe(0, result.Output + result.Error);
    }

    [UnixTheory]
    [InlineData(78, "--max-age", "40m")]
    [InlineData(78, "--token-file", "token", "--directory", "credentials")]
    [InlineData(1, "--token-file", "token", "--max-age", "40")]
    [InlineData(1, "--token-file", "token", "--max-age", "0m")]
    [InlineData(1, "--token-file", "token", "--max-age", "-5m")]
    [InlineData(1, "--token-file", "token", "--max-age", "1.5h")]
    [InlineData(1, "--token-file", "token", "--max-age", "99999999999999999999h")]
    public async Task A_maximum_age_without_a_token_file_and_a_malformed_one_are_refused(int expected, params string[] arguments)
    {
        // Arrange
        using var tool = new ToolHarness();

        // Act
        var result = await tool.Run(["status", .. arguments]);

        // Assert
        result.ExitCode.ShouldBe(expected, result.Output + result.Error);
        result.Error.ShouldNotBeEmpty();
    }
}
