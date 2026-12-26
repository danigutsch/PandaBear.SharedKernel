using System.Runtime.Versioning;

namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>Tests that <see cref="GitProgram"/> reads nothing but the configuration that it is asked about.</summary>
[Trait(TestTraitNames.CapabilityName, "GitHome")]
[UnsupportedOSPlatform("windows")]
public sealed class GitProgramTests
{
    /// <summary>The variables that a shell sets itself.</summary>
    private static readonly string[] Shell = ["PWD", "OLDPWD", "SHLVL", "_"];

    [UnixFact]
    public async Task Git_gets_no_variable_of_the_caller_and_finds_no_repository()
    {
        // Arrange
        using HomeScenario home = new();
        GitProgram git = new(home.Home) { Executable = home.Program("git", "env") };

        // Act
        var answer = await git.Ask("file", default, ["--list"], TestContext.Current.CancellationToken);

        // Assert
        var variables = answer.ShouldNotBeNull().ShouldHaveSingleItem().Split('\n', StringSplitOptions.RemoveEmptyEntries);
        variables.Where(static line => !Shell.Contains(line.Split('=')[0])).Order(StringComparer.Ordinal).ToArray().ShouldBe(
        [
            "GIT_CONFIG_GLOBAL=/dev/null",
            "GIT_CONFIG_NOSYSTEM=1",
            $"GIT_DIR={home.Home}/.no-git-repository",
            "GIT_TERMINAL_PROMPT=0",
            $"HOME={home.Home}",
            "LC_ALL=C",
            "PATH=/usr/bin:/bin",
        ]);
        variables.ShouldContain("PWD=/");
    }

    [UnixFact]
    public async Task Settings_for_a_credential_question_are_only_in_a_private_file()
    {
        // Arrange
        using HomeScenario home = new();
        const string script = """
            { printf '%s\n' "$@"; env; } > "$HOME/seen"
            cat "$GIT_CONFIG_GLOBAL" > "$HOME/file"
            ls -ld "$GIT_CONFIG_GLOBAL" "$(dirname "$GIT_CONFIG_GLOBAL")" > "$HOME/modes"
            printf '%s' "$GIT_CONFIG_GLOBAL" > "$HOME/path"
            """;
        GitProgram git = new(home.Home) { Executable = home.Program("git", script) };

        // Act
        var (isAnswered, _) = await git.Fill(
            "https://host.invalid", [("credential.https://one:example-password@host.invalid.helper", "example-command")], TestContext.Current.CancellationToken);

        // Assert
        isAnswered.ShouldBeTrue();
        home.Installed("seen").ShouldNotContain("example-", StringComparison.Ordinal);
        home.Installed("file").ShouldContain("example-password", StringComparison.Ordinal);
        home.Installed("file").ShouldContain("example-command", StringComparison.Ordinal);
        home.Installed("modes").ShouldContain("-rw-------", StringComparison.Ordinal);
        home.Installed("modes").ShouldContain("drwx------", StringComparison.Ordinal);
        Directory.Exists(Path.GetDirectoryName(home.Installed("path"))).ShouldBeFalse();
    }

    [UnixFact]
    public async Task The_file_with_the_settings_is_removed_when_git_does_not_answer()
    {
        // Arrange
        using HomeScenario home = new();
        GitProgram git = new(home.Home)
        {
            Executable = home.Program("git", "printf '%s' \"$GIT_CONFIG_GLOBAL\" > \"$HOME/path\"\nexec sleep 60"),
            Limit = TimeSpan.FromSeconds(1),
        };
        Func<Task> fill = async () => await git.Fill("https://host.invalid", [("credential.helper", "example")], TestContext.Current.CancellationToken);

        // Act
        _ = await fill.ShouldThrow<TimeoutException>();

        // Assert
        var path = home.Installed("path");
        path.ShouldNotBe("/dev/null");
        Directory.Exists(Path.GetDirectoryName(path)).ShouldBeFalse();
    }

    [UnixTheory]
    [InlineData("credential.helper", "")]
    [InlineData("credential..helper", " a \"b\" \\ c ; # d ")]
    [InlineData("credential.https://one:p\"w\\x@host.invalid/#a;b].helper", "a\nb\tc")]
    [InlineData("credential.https://host.invalid.usehttppath", "true")]
    public async Task Git_reads_a_written_setting_back(string key, string value)
    {
        // Arrange
        using HomeScenario home = new();
        GitProgram git = new(home.Home);

        // Act
        var entries = await git.List(System.Text.Encoding.UTF8.GetBytes(GitText.Entry(key, value)), TestContext.Current.CancellationToken);

        // Assert
        entries.ShouldNotBeNull().ShouldBe([$"{key}\n{value}"]);
    }

    [UnixFact]
    public async Task A_missing_program_is_reported()
    {
        // Arrange
        using HomeScenario home = new();
        GitProgram git = new(home.Home) { Executable = null };
        Func<Task> list = async () => await git.List(default, TestContext.Current.CancellationToken);

        // Act, Assert
        var exception = await list.ShouldThrow<InvalidOperationException>();
        exception.Message.ShouldBe("Git is needed to read the Git configuration, and it is not installed.");
    }

    [UnixFact]
    public async Task A_program_that_does_not_answer_is_stopped()
    {
        // Arrange
        using HomeScenario home = new();
        GitProgram git = new(home.Home) { Executable = home.Program("git", "exec sleep 60"), Limit = TimeSpan.FromMilliseconds(200) };
        Func<Task> list = async () => await git.List(default, TestContext.Current.CancellationToken);

        // Act, Assert
        _ = await list.ShouldThrow<TimeoutException>();
    }

    [UnixTheory]
    [InlineData("exit 0", null)]
    [InlineData("exit 3", "Git exited with 3")]
    [InlineData("echo 'fatal: no https://one:example-password@host' >&2; exit 128", "no https://one:***@host")]
    public async Task A_refusal_has_the_reason_of_git_without_a_password(string script, string? expected)
    {
        // Arrange
        using HomeScenario home = new();
        GitProgram git = new(home.Home) { Executable = home.Program("git", script) };

        // Act
        var reason = await git.Refusal("file", ["--list"], TestContext.Current.CancellationToken);

        // Assert
        reason.ShouldBe(expected);
    }
}
