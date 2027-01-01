using System.Runtime.Versioning;

namespace SharedKernel.GitHubApp.Tool.Tests.Component;

/// <summary>Tests the service unit that the README documents.</summary>
[Trait(TestTraitNames.CapabilityName, "GitHubApp")]
[UnsupportedOSPlatform("windows")]
public sealed class DocumentedServiceTests
{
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
        readme.ShouldContain($"RestartPreventExitStatus=1 {CommandRun.Credentials} {CommandRun.Refused} {CommandRun.InvalidInput}");
        readme.ShouldContain("Restart=on-failure");
    }
}
