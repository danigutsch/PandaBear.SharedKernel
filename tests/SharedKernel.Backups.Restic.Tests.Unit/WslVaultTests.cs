namespace SharedKernel.Backups.Restic.Tests.Unit;

/// <summary>Tests how the passwords of the scheduled backup are read from a vault in a distribution.</summary>
[Trait(TestTraitNames.CapabilityName, "WindowsBackupTask")]
public sealed class WslVaultTests
{
    private readonly WindowsCredentialScenario _scenario = new();

    [Fact]
    public async Task Every_program_runs_in_the_distribution_through_the_system_directory_without_a_shell()
    {
        // Arrange
        string[] prefix = ["--distribution", "Example Linux", "--exec"];
        const string path = "PATH=/home/person/bin:/usr/local/bin:/usr/bin:/bin";

        // Act
        await _scenario.Run(apply: false);

        // Assert
        _scenario.Runner.Runs.Select(static run => run.Arguments.Skip(3)).ShouldBe(
        [
            ["/usr/bin/id", "-u"],
            ["/usr/bin/printenv", "HOME"],
            ["/usr/bin/env", path, "/home/person/bin/vault", "unlocked"],
            ["/usr/bin/env", path, "/home/person/bin/vault", "get", "--field", "password", "--", "laptop account"],
            ["/usr/bin/env", path, "/home/person/bin/vault", "get", "--field", "key", "--", "laptop repository"],
        ]);
        _scenario.Runner.Runs.ShouldAllSatisfy(run =>
        {
            run.StartInfo.FileName.ShouldBe(@"C:\Windows\System32\wsl.exe");
            run.Arguments.Take(3).ShouldBe(prefix);
            run.StartInfo.UseShellExecute.ShouldBeFalse();
            run.StartInfo.RedirectStandardInput.ShouldBeTrue();
        });
    }

    [Fact]
    public async Task The_variable_that_hands_windows_variables_to_linux_is_removed()
    {
        // Arrange
        using EnvironmentVariableScope variable = new("WSLENV", "RBW_PROFILE/u");

        // Act
        await _scenario.Run(apply: false);

        // Assert
        _scenario.Runner.Runs.ShouldNotBeEmpty();
        _scenario.Runner.Runs.ShouldAllSatisfy(static run => run.StartInfo.Environment.ContainsKey("WSLENV").ShouldBeFalse());
    }

    [Fact]
    public async Task An_absolute_program_needs_no_home_directory()
    {
        // Arrange
        _scenario.Vault = WindowsCredentialScenario.Declare() with { Program = "/opt/vault" };
        _scenario.Answers.Remove("/usr/bin/printenv HOME");
        foreach (var (command, answer) in _scenario.Answers.ToArray())
        {
            _scenario.Answers[command.Replace("/home/person/bin/vault", "/opt/vault", StringComparison.Ordinal)] = answer;
        }

        // Act
        var finding = await _scenario.Run(apply: true);

        // Assert
        finding.Verdict.ShouldBe(BackupVerdict.Passed);
    }

    [Theory]
    [InlineData("/usr/bin/id -u", null, "The WSL distribution of the vault cannot be used.")]
    [InlineData("/usr/bin/id -u", "0", "must be an account other than root")]
    [InlineData("/usr/bin/id -u", "person", "must be an account other than root")]
    [InlineData("/usr/bin/printenv HOME", null, "The WSL distribution of the vault cannot be used.")]
    [InlineData("/usr/bin/printenv HOME", "/", "is not a usable path")]
    [InlineData("/usr/bin/printenv HOME", "home/person", "is not a usable path")]
    [InlineData("/usr/bin/printenv HOME", "~/person", "is not a usable path")]
    [InlineData("/usr/bin/printenv HOME", "/home/../root", "is not a usable path")]
    [InlineData("/usr/bin/printenv HOME", "/home/a:/tmp", "is not a usable path")]
    [InlineData("/usr/bin/printenv HOME", "/home/a=b", "is not a usable path")]
    [InlineData("/usr/bin/printenv HOME", "/home/a\n/home/b", "is not a usable path")]
    [InlineData("/home/person/bin/vault unlocked", null, "The vault is locked.")]
    [InlineData("/home/person/bin/vault get --field password -- laptop account", null, "no usable password of the account")]
    [InlineData("/home/person/bin/vault get --field password -- laptop account", "", "no usable password of the account")]
    [InlineData("/home/person/bin/vault get --field password -- laptop account", "two\nlines", "no usable password of the account")]
    [InlineData("/home/person/bin/vault get --field password -- laptop account", "with space", "A password of the vault has a space")]
    [InlineData("/home/person/bin/vault get --field password -- laptop account", "quote\"", "A password of the vault has a space")]
    [InlineData("/home/person/bin/vault get --field key -- laptop repository", null, "no usable password of the repository")]
    [InlineData("/home/person/bin/vault get --field key -- laptop repository", "back\\slash", "A password of the vault has a space")]
    [InlineData("/home/person/bin/vault get --field key -- laptop repository", "quote'", "A password of the vault has a space")]
    [InlineData("/home/person/bin/vault get --field key -- laptop repository", "caf\u00e9", "A password of the vault has a space")]
    public async Task An_answer_that_cannot_be_used_leaves_the_file_as_it_is(string command, string? answer, string message)
    {
        // Arrange
        ArgumentNullException.ThrowIfNull(command);
        _scenario.Write(WindowsCredentialScenario.CredentialFile, "RESTIC_PASSWORD=old");
        _scenario.Answers.Remove(command);
        if (answer is not null)
        {
            _scenario.Answers[command] = answer;
        }
        Func<Task> run = async () => await _scenario.Run(apply: true);

        // Act
        var exception = await run.ShouldThrow<InvalidOperationException>();

        // Assert
        _scenario.ShouldHaveRefused(exception, message);
        _scenario.Files.Changes.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(8193, "no usable password of the repository")]
    [InlineData(8192, "is larger than 16 KiB")]
    public async Task Passwords_that_make_a_file_that_the_job_refuses_are_not_written(int length, string message)
    {
        // Arrange
        _scenario.Answers["/home/person/bin/vault get --field password -- laptop account"] = new string('a', 8192);
        _scenario.Answers["/home/person/bin/vault get --field key -- laptop repository"] = new string('b', length);
        Func<Task> run = async () => await _scenario.Run(apply: true);

        // Act
        var exception = await run.ShouldThrow<InvalidOperationException>();

        // Assert
        _scenario.ShouldHaveRefused(exception, message);
        _scenario.Files.Changes.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_distribution_that_does_not_answer_is_refused()
    {
        // Arrange
        _scenario.Runner = ScriptedProcessRunner.Throwing(new TimeoutException("too slow"));
        Func<Task> run = async () => await _scenario.Run(apply: true);

        // Act
        var exception = await run.ShouldThrow<InvalidOperationException>();

        // Assert
        _scenario.ShouldHaveRefused(exception, "did not answer in time");
    }
}
