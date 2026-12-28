namespace SharedKernel.GitHubApp.Tool.Tests.Component;

/// <summary>Tests that no command reads or writes credential files in a directory that the command line does not name.</summary>
[Trait(TestTraitNames.CapabilityName, "GitHubApp")]
public sealed class MissingDirectoryTests
{
    [Theory]
    [InlineData(1, "init", "--app-id", "11", "--installation-id", "22", "--private-key", "downloaded.pem")]
    [InlineData(1, "init", "--app-id", "11", "--installation-id", "22", "--private-key", "downloaded.pem", "--force")]
    [InlineData(1, "token", "--permissions", "contents=read", "--all-repositories")]
    [InlineData(1, "token", "--config", "../token-settings.json")]
    [InlineData(78, "status")]
    [InlineData(78, "publish", "--repository", "o/r", "--branch", "feature/a", "--base", "HEAD~1", "--head", "HEAD")]
    [InlineData(78, "publish", "--repository", "o/r", "--branch", "feature/a", "--base", "HEAD~1", "--head", "HEAD", "--force")]
    [InlineData(78, "merge", "--repository", "o/r", "--branch", "feature/upper", "--from", "feature/lower")]
    [InlineData(78, "merge", "--repository", "o/r", "--branch", "feature/upper", "--from", "feature/lower", "--force")]
    [InlineData(78, "verify-live", "--repository", "o/r")]
    [InlineData(78, "verify-live", "--repository", "o/r", "--force")]
    public async Task A_command_that_needs_the_credential_files_requires_their_directory(int expected, params string[] arguments)
    {
        // Arrange
        using var tool = new ToolHarness();
        tool.WriteKey();
        tool.WriteSettings();
        var before = Directory.GetFileSystemEntries(tool.Home, "*", SearchOption.AllDirectories);

        // Act
        var result = await tool.Run(arguments);

        // Assert
        result.ExitCode.ShouldBe(expected, result.Output + result.Error);
        result.Error.ShouldContain("--directory", StringComparison.Ordinal);
        tool.GitHub.Handler.Requests.ShouldBeEmpty();
        Directory.GetFileSystemEntries(tool.Home, "*", SearchOption.AllDirectories).ShouldBe(before);
    }
}
