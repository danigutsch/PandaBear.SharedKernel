namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>Tests what <see cref="GitHubCliBridge"/> launches and when it refuses.</summary>
[Trait(TestTraitNames.CapabilityName, "GitHubCliBridge")]
public sealed class GitHubCliBridgeTests
{
    [LinuxFact]
    public async Task A_command_gets_the_token_of_the_keyring_and_a_configuration_that_does_not_exist()
    {
        // Arrange
        using GitHubCliBridgeScenario account = new();

        // Act
        var launch = await account.Prepare("github.com", "pr", "list");

        // Assert
        launch.Program.ShouldBe(account.Cli);
        launch.OwnerOnlyFiles.ShouldBeTrue();
        launch.Environment["GH_TOKEN"].ShouldBe(GitHubCliBridgeScenario.Token);
        launch.Environment["GH_HOST"].ShouldBe("github.com");
        launch.Environment["GITHUB_TOKEN"].ShouldBeNull();
        launch.Environment["GH_REPO"].ShouldBeNull();
        var configuration = launch.Environment["GH_CONFIG_DIR"]!;
        Path.GetDirectoryName(configuration).ShouldBe(account.RuntimeDirectory);
        Directory.Exists(configuration).ShouldBeFalse();
    }

    [LinuxFact]
    public async Task A_server_host_gets_the_token_in_the_enterprise_variable()
    {
        // Arrange
        using GitHubCliBridgeScenario account = new();

        // Act
        var launch = await account.Prepare("git.example.invalid", "pr", "list");

        // Assert
        launch.Environment["GH_ENTERPRISE_TOKEN"].ShouldBe(GitHubCliBridgeScenario.Token);
        launch.Environment["GH_TOKEN"].ShouldBeNull();
    }

    [LinuxFact]
    public async Task An_auth_command_goes_to_the_installation_that_holds_the_login_without_a_token()
    {
        // Arrange
        using GitHubCliBridgeScenario account = new();

        // Act
        var launch = await account.Prepare("github.com", "auth", "status");

        // Assert
        launch.Program.ShouldBe(account.CredentialCli);
        launch.OwnerOnlyFiles.ShouldBeFalse();
        launch.Environment.Values.ShouldAllSatisfy(static value => value.ShouldBeNull());
        account.Runner.Runs.ShouldNotContain(run => run.FileName == account.CredentialCli);
    }

    [LinuxTheory]
    [InlineData(1, "secret-output")]
    [InlineData(0, "")]
    [InlineData(0, "null\n")]
    [InlineData(0, "two words\n")]
    [InlineData(0, "one\ntwo\n")]
    public async Task An_answer_that_is_not_one_token_is_refused_without_showing_it(int exitCode, string output)
    {
        // Arrange
        using GitHubCliBridgeScenario account = new() { Status = new ProcessOutput(exitCode, output, "secret-error") };
        Func<Task> prepare = async () => await account.Prepare("github.com", "pr", "list");

        // Act
        var exception = await prepare.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldBe("The keyring of the program of credentialCli has no active login for github.com.");
        exception.InnerException.ShouldBeNull();
    }

    [LinuxFact]
    public async Task A_program_that_is_the_shim_itself_is_refused()
    {
        // Arrange
        using GitHubCliBridgeScenario account = new();
        account.Test = arguments => arguments[0] is "-x" or "-O" || (arguments[0] == account.Cli && arguments[^1].EndsWith("bin/gh", StringComparison.Ordinal));
        Func<Task> prepare = async () => await account.Prepare("github.com", "pr", "list");

        // Act
        var exception = await prepare.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldBe("The program of cli is the file that starts the bridge.");
    }

    [LinuxFact]
    public async Task A_program_that_does_not_exist_is_refused()
    {
        // Arrange
        using GitHubCliBridgeScenario account = new();
        File.Delete(account.CredentialCli);
        Func<Task> prepare = async () => await account.Prepare("github.com", "auth", "status");

        // Act
        var exception = await prepare.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldBe("The program of credentialCli does not exist or cannot be executed.");
    }

    [LinuxFact]
    public async Task A_runtime_directory_of_another_account_is_refused_before_the_token_is_read()
    {
        // Arrange
        using GitHubCliBridgeScenario account = new() { Test = static arguments => arguments[0] == "-x" };
        Func<Task> prepare = async () => await account.Prepare("github.com", "pr", "list");

        // Act
        var exception = await prepare.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldStartWith("XDG_RUNTIME_DIR must name a directory", StringComparison.Ordinal);
        account.Runner.Runs.ShouldNotContain(run => run.FileName == account.CredentialCli);
    }

    [Theory]
    [InlineData("localhost", "/usr/bin/gh", "host must be")]
    [InlineData("GitHub.com", "/usr/bin/gh", "host must be")]
    [InlineData("a\"b.example.invalid", "/usr/bin/gh", "host must be")]
    [InlineData("github.com", "gh", "cli must be")]
    public void An_invalid_declaration_is_refused(string host, string cli, string message)
    {
        // Arrange
        Action create = () => _ = new GitHubCliBridge(
            new GitHubCliBridgeDeclaration(host, "/usr/bin/gh", cli), ScriptedProcessRunner.InOrder(), Path.GetTempPath(), null);

        // Act
        var exception = create.ShouldThrow<ArgumentException>();

        // Assert
        exception.Message.ShouldStartWith(message, StringComparison.Ordinal);
    }
}
