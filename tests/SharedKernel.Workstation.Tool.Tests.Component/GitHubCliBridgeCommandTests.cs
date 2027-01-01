namespace SharedKernel.Workstation.Tool.Tests.Component;

/// <summary>Tests <c>workstation gh-bridge</c>, also as a real process that another program replaces.</summary>
[Trait(TestTraitNames.CapabilityName, "WorkstationCommands")]
public sealed class GitHubCliBridgeCommandTests
{
    private const string Token = "example-token";

    [LinuxFact]
    public async Task Every_argument_after_the_separator_goes_to_the_program_as_it_is()
    {
        // Arrange
        using var harness = WorkstationHarness.WithGitHubClis(Token);

        // Act
        var run = await harness.Run("gh-bridge", "--", "pr", "list", "--root", "x", "@file", "--", "--help", "[diagram]");

        // Assert
        run.ShouldSucceedQuietly();
        var (launch, argumentCount) = harness.Replacements.ShouldHaveSingleItem();
        launch.Program.ShouldBe(Path.Join(harness.Root, "gh"));
        launch.Environment["GH_TOKEN"].ShouldBe(Token);
        argumentCount.ShouldBe(8);
    }

    [Theory]
    [InlineData("gh-bridge pr list")]
    [InlineData("gh-bridge pr -- list")]
    [InlineData("gh-bridge")]
    public async Task Arguments_that_do_not_all_follow_the_separator_exit_2(string commandLine)
    {
        // Arrange
        using WorkstationHarness harness = new(WorkstationHarness.GitHubSection);

        // Act
        var run = await harness.Run(ToolReadme.Arguments(commandLine));

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "Put -- before the arguments of the GitHub CLI.");
        harness.Replacements.ShouldBeEmpty();
    }

    [Fact]
    public async Task Arguments_for_another_host_exit_2_before_any_program_runs()
    {
        // Arrange
        using WorkstationHarness harness = new(WorkstationHarness.GitHubSection);

        // Act
        var run = await harness.Run("gh-bridge", "--", "api", "https://other.example.invalid/user");

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "The bridge serves only github.com.");
        harness.Commands.ShouldBeEmpty();
    }

    [LinuxFact]
    public async Task The_real_tool_becomes_the_program_and_returns_its_exit_code()
    {
        // Arrange
        using WorkstationHarness harness = new(WorkstationHarness.GitHubSection);
        harness.WriteScript("credential-gh", $"printf '%s\\n' {Token}");
        harness.WriteScript("gh", """
            ignored=$(sed -n 's/^SigIgn:[[:space:]]*//p' /proc/self/status)
            printf '%s|' "$GH_TOKEN" "$GH_HOST" "${GH_REPO-unset}" "$(umask)" "ignores closed pipes: $(( (0x$ignored >> 12) & 1 ))" "$@"; exit 7
            """);

        // Act
        var result = await harness.RunProcess("gh-bridge", "--root", harness.Root, "--", "pr", "two words", "", "@file", "\u00fc");

        // Assert
        result.StandardError.ShouldBeEmpty();
        result.StandardOutput.ShouldBe($"{Token}|github.com|unset|0077|ignores closed pipes: 0|pr|two words||@file|\u00fc|");
        result.ExitCode.ShouldBe(7);
    }
}
