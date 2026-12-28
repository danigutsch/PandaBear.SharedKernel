namespace SharedKernel.Secrets.Tool.Tests.Component;

/// <summary>Tests <c>run --value-stdin</c> with a fake standard input and a fake program.</summary>
[Trait(TestTraitNames.CapabilityName, "Secrets")]
public sealed class RunInputCommandTests
{
    [Fact]
    public async Task The_value_reaches_the_program_without_an_identity_or_a_creation_rule()
    {
        // Arrange
        using var repository = SecretsToolScenario.Unconfigured();
        var runner = ScriptedToolRunner.Unused();
        runner.Attached = static _ => 5;
        var program = RunCommandLine.Program(repository);

        // Act
        var run = await RunCommandLine.RunWithInput(repository, runner, new RecordedInput("hunter2\n"), "--", program, "--root", "a b");

        // Assert
        run.ExitCode.ShouldBe(5);
        run.Output.ShouldBe(string.Empty);
        run.Error.ShouldBe(string.Empty);
        var request = runner.Requests.ShouldHaveSingleItem();
        request.Executable.ShouldBe(program);
        request.Arguments.ShouldBe(["--root", "a b"]);
        request.Environment.ShouldHaveSingleItem().ShouldBe(new KeyValuePair<string, string>("CLIENT_KEY", "hunter2"));
        request.HasEndedInput.ShouldBeTrue();
    }

    [Fact]
    public async Task An_identity_variable_of_the_host_does_not_matter()
    {
        // Arrange
        using var repository = SecretsToolScenario.Unconfigured();
        var runner = ScriptedToolRunner.Unused();
        runner.Attached = static _ => 0;
        Dictionary<string, string> variables = new() { ["SOPS_AGE_KEY_FILE"] = "/keys/id.txt" };

        // Act
        var run = await SecretsToolHarness.RunWithInput(
            repository.Root, runner, new RecordedInput("hunter2"), isInputTerminal: false, variables,
            "run", "--value-stdin", "--variable", "CLIENT_KEY", "--", RunCommandLine.Program(repository));

        // Assert
        run.ShouldSucceed();
    }

    [Theory]
    [InlineData("--secret", "secrets/app.sops.yaml#db.password", "Pass either --secret or --value-stdin, not both.")]
    [InlineData("--identity", "/keys/id.txt", "--identity needs --secret: --value-stdin reads no encrypted file.")]
    [InlineData("--rules-root", "/", "--rules-root needs --secret: --value-stdin reads no encrypted file.")]
    [InlineData("--root", "/", "--root needs --secret: --value-stdin reads no encrypted file.")]
    public async Task An_option_of_an_encrypted_file_is_refused(string option, string value, string expected)
    {
        // Arrange
        using var repository = SecretsToolScenario.WithEncryptedSecret();
        var runner = ScriptedToolRunner.Unused();
        RecordedInput input = new("hunter2");

        // Act
        var run = await RunCommandLine.RunWithInput(repository, runner, input, option, value, "--", RunCommandLine.Program(repository));

        // Assert
        run.ShouldFail(1, expected);
        input.IsOpened.ShouldBeFalse();
        runner.Requests.ShouldBeEmpty();
    }

    [Theory]
    [InlineData]
    [InlineData("--value-stdin", "false")]
    public async Task A_run_without_a_source_of_the_value_is_refused(params string[] words)
    {
        // Arrange
        using var repository = SecretsToolScenario.WithEncryptedSecret();

        // Act
        var run = await SecretsToolHarness.Run(repository.Root, ["run", .. words, "--variable", "CLIENT_KEY", "--", RunCommandLine.Program(repository)]);

        // Assert
        run.ShouldFail(1, "Pass --secret for a value in an encrypted file, or --value-stdin for a value on standard input.");
    }

    [Fact]
    public async Task A_terminal_is_not_read()
    {
        // Arrange
        using var repository = SecretsToolScenario.Unconfigured();
        var runner = ScriptedToolRunner.Unused();
        RecordedInput input = new("hunter2");

        // Act
        var run = await SecretsToolHarness.RunWithInput(
            repository.Root, runner, input, isInputTerminal: true, variables: null,
            "run", "--value-stdin", "--variable", "CLIENT_KEY", "--", RunCommandLine.Program(repository));

        // Assert
        run.ShouldFail(125, "--value-stdin needs a pipe, and standard input is a terminal. Nothing was read or started.");
        input.IsOpened.ShouldBeFalse();
        runner.Requests.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(1, "Put -- before the program", "/bin/client")]
    [InlineData(125, "absolute path", "--", "client")]
    [InlineData(125, "LD_PRELOAD", "--variable", "LD_PRELOAD", "--", "/bin/client")]
    [InlineData(127, "does not exist", "--", "/missing/client")]
    public async Task A_bad_command_line_reads_and_starts_nothing(int exitCode, string expected, params string[] words)
    {
        // Arrange
        using var repository = SecretsToolScenario.Unconfigured();
        var runner = ScriptedToolRunner.Unused();
        RecordedInput input = new("hunter2");

        // Act
        var run = await RunCommandLine.RunWithInput(repository, runner, input, words);

        // Assert
        run.ShouldFail(exitCode, expected);
        input.IsOpened.ShouldBeFalse();
        runner.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_refused_value_is_not_shown()
    {
        // Arrange
        using var repository = SecretsToolScenario.Unconfigured();

        // Act
        var run = await RunCommandLine.RunWithInput(repository, ScriptedToolRunner.Unused(), new RecordedInput("hunter2\0"), "--", RunCommandLine.Program(repository));

        // Assert
        run.ShouldFail(125, "The value from standard input must be text");
        run.Error.ShouldNotContain("hunter2", StringComparison.Ordinal);
        run.Output.ShouldBe(string.Empty);
    }

    [Fact]
    public async Task Help_needs_no_source_of_the_value()
    {
        // Arrange
        using var repository = SecretsToolScenario.Unconfigured();

        // Act
        var run = await SecretsToolHarness.Run(repository.Root, "run", "--help");

        // Assert
        run.ShouldSucceed();
        run.Output.ShouldContain("--value-stdin", StringComparison.Ordinal);
    }
}
