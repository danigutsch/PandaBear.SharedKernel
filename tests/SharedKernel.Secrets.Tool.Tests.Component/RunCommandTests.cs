using System.Diagnostics;
using System.Runtime.Versioning;

namespace SharedKernel.Secrets.Tool.Tests.Component;

/// <summary>Tests <c>run</c> with a fake sops and a fake program.</summary>
[Trait(TestTraitNames.CapabilityName, "Secrets")]
public sealed class RunCommandTests
{
    [Fact]
    public async Task The_words_after_the_separator_reach_the_program_unchanged()
    {
        // Arrange
        using var repository = SecretsToolScenario.WithEncryptedSecret();
        var runner = ScriptedToolRunner.Succeeding("hunter2");
        runner.Attached = static _ => 5;
        var program = RunCommandLine.Program(repository);

        // Act
        var run = await SecretsToolHarness.Run(
            repository.Root,
            runner,
            SecretsToolHarness.ResolveAll,
            standardInput: null,
            new Dictionary<string, string> { ["SOPS_AGE_KEY_FILE"] = "/keys/id.txt", ["HTTPS_PROXY"] = "proxy", ["HOME"] = "/home/fixture", ["UNLISTED"] = "x" },
            "run", "--secret", SecretsToolScenario.SecretFile + "#db.password", "--variable", "CLIENT_KEY", "--pass", "HTTPS_PROXY", "--", program, "--root", "-x", "a b");

        // Assert
        run.ExitCode.ShouldBe(5);
        run.Output.ShouldBe(string.Empty);
        run.Error.ShouldBe(string.Empty);
        var request = runner.Requests[^1];
        request.Executable.ShouldBe(program);
        request.Arguments.ShouldBe(["--root", "-x", "a b"]);
        request.Environment.Keys.Order(StringComparer.Ordinal).ToArray().ShouldBe(["CLIENT_KEY", "HOME", "HTTPS_PROXY"]);
        request.Environment["CLIENT_KEY"].ShouldBe("hunter2");
        runner.Requests[0].Arguments.ShouldContain("--extract");
    }

    [Fact]
    public async Task A_missing_identity_starts_nothing()
    {
        // Arrange
        using var repository = SecretsToolScenario.WithEncryptedSecret();
        var runner = ScriptedToolRunner.Unused();

        // Act
        var run = await SecretsToolHarness.Run(
            repository.Root, runner, SecretsToolHarness.ResolveAll, standardInput: null, variables: null,
            "run", "--secret", SecretsToolScenario.SecretFile + "#db.password", "--variable", "CLIENT_KEY", "--", RunCommandLine.Program(repository));

        // Assert
        run.ShouldFail(125, "No identity file");
        runner.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_cancellation_before_the_start_says_that_nothing_was_started()
    {
        // Arrange
        using var repository = SecretsToolScenario.WithEncryptedSecret();
        ScriptedToolRunner runner = new(static _ => throw new OperationCanceledException());

        // Act
        var run = await RunCommandLine.Run(repository, runner, "--", RunCommandLine.Program(repository));

        // Assert
        run.ShouldFail(125, "canceled");
    }

    [Fact]
    public async Task A_relative_program_is_refused()
    {
        // Arrange
        using var repository = SecretsToolScenario.WithEncryptedSecret();

        // Act
        var run = await SecretsToolHarness.Run(
            repository.Root, ScriptedToolRunner.Unused(), SecretsToolHarness.ResolveAll, standardInput: null, variables: null,
            "run", "--identity", "/keys/id.txt", "--secret", SecretsToolScenario.SecretFile + "#db.password", "--variable", "CLIENT_KEY", "--", "client");

        // Assert
        run.ShouldFail(125, "absolute path");
    }

    [Theory]
    [InlineData("-h", "db")]
    [InlineData("--help")]
    [InlineData("--variable", "OTHER")]
    [InlineData("--pass", "HOME")]
    [InlineData("--", "-h")]
    [InlineData("plain")]
    public async Task Words_before_the_separator_start_nothing(params string[] words)
    {
        // Arrange
        using var repository = SecretsToolScenario.WithEncryptedSecret();
        var runner = ScriptedToolRunner.Unused();

        // Act
        var run = await RunCommandLine.Run(repository, runner, [RunCommandLine.Program(repository), .. words]);

        // Assert
        run.ShouldFail(1, "Put -- before the program");
        run.Output.ShouldBe(string.Empty);
        runner.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_response_file_with_a_program_before_the_separator_starts_nothing()
    {
        // Arrange
        using var repository = SecretsToolScenario.WithEncryptedSecret();
        repository.Write("words.txt", $"{RunCommandLine.Program(repository)}\n-h\n");
        var runner = ScriptedToolRunner.Unused();

        // Act
        var run = await RunCommandLine.Run(repository, runner, "@" + repository.PathOf("words.txt"));

        // Assert
        run.ShouldFail(1, "Put -- before the program");
        runner.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_response_file_after_the_separator_stays_a_word_of_the_program()
    {
        // Arrange
        using var repository = SecretsToolScenario.WithEncryptedSecret();
        repository.Write("words.txt", "--help\n");
        var word = "@" + repository.PathOf("words.txt");
        var runner = ScriptedToolRunner.Succeeding("hunter2");
        runner.Attached = static _ => 0;

        // Act
        var run = await RunCommandLine.Run(repository, runner, "--", RunCommandLine.Program(repository), word, "--", "-h");

        // Assert
        run.ShouldSucceed();
        runner.Requests[^1].Arguments.ShouldBe([word, "--", "-h"]);
    }

    [Fact]
    public async Task Help_decrypts_nothing()
    {
        // Arrange
        using var repository = SecretsToolScenario.WithEncryptedSecret();
        var runner = ScriptedToolRunner.Unused();

        // Act
        var run = await RunCommandLine.Run(repository, runner, "--help");

        // Assert
        run.ShouldSucceed();
        run.Output.ShouldContain("--variable", StringComparison.Ordinal);
        runner.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_missing_root_starts_nothing()
    {
        // Arrange
        using var repository = SecretsToolScenario.WithEncryptedSecret();

        // Act
        var run = await RunCommandLine.Run(repository, ScriptedToolRunner.Unused(), "--root", repository.PathOf("missing"), "--", RunCommandLine.Program(repository));

        // Assert
        run.ExitCode.ShouldBe(125);
    }

    [Fact]
    public async Task Rules_of_another_root_decide()
    {
        // Arrange
        using var repository = SecretsToolScenario.WithEncryptedSecret();
        using var trusted = SecretsToolScenario.WithOneRecipient();
        var runner = ScriptedToolRunner.Unused();

        // Act
        var run = await RunCommandLine.Run(repository, runner, "--rules-root", trusted.Root, "--", RunCommandLine.Program(repository));

        // Assert
        run.ShouldFail(125, "recipients of its creation rule");
        runner.Requests.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    public async Task An_empty_rules_root_is_a_command_line_error(string rulesRoot)
    {
        // Arrange
        using var repository = SecretsToolScenario.WithEncryptedSecret();
        var runner = ScriptedToolRunner.Unused();

        // Act
        var run = await RunCommandLine.Run(repository, runner, "--rules-root", rulesRoot, "--", RunCommandLine.Program(repository));

        // Assert
        run.ShouldFail(1, "--rules-root requires a directory path.");
        runner.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_relative_rules_root_starts_at_the_working_directory()
    {
        // Arrange
        using var repository = SecretsToolScenario.WithEncryptedSecret();
        var runner = ScriptedToolRunner.Succeeding("hunter2");
        runner.Attached = static _ => 0;

        // Act
        var run = await RunCommandLine.Run(repository, runner, "--rules-root", "../" + Path.GetFileName(repository.Root), "--", RunCommandLine.Program(repository));

        // Assert
        run.ShouldSucceed();
    }

    [LinuxTheory]
    [InlineData("HUP", "trap 'exit 42' TERM; echo ready > ready; for i in $(seq 1200); do sleep 0.05; done", 42)]
    [InlineData("TERM", "trap 'exit 42' TERM; echo ready > ready; for i in $(seq 1200); do sleep 0.05; done", 42)]
    [InlineData("INT", "trap 'exit 42' TERM; echo ready > ready; for i in $(seq 1200); do [ -e signaled ] && break; sleep 0.05; done; sleep 1; exit 9", 9)]
    [InlineData("QUIT", "trap 'exit 42' TERM; echo ready > ready; for i in $(seq 1200); do [ -e signaled ] && break; sleep 0.05; done; sleep 1; exit 9", 9)]
    [UnsupportedOSPlatform("windows")]
    public async Task A_signal_to_the_tool_lets_the_program_end_by_itself(string signal, string script, int expected)
    {
        // Arrange
        using var repository = SecretsToolScenario.WithEncryptedSecret();
        RunCommandLine.Script(repository, "sops", "printf hunter2");

        // WHY: a shell starts a background job with INT and QUIT ignored, and the tool would inherit that from the test run.
        ProcessStartInfo start = new("/usr/bin/env") { WorkingDirectory = repository.Root };
        start.Environment["PATH"] = $"{repository.Root}:/usr/bin:/bin";
        foreach (var word in (string[])["--default-signal", Path.Combine(AppContext.BaseDirectory, "SharedKernel.Secrets.Tool"), "run", .. RunCommandLine.Options, "--root", repository.Root, "--", RunCommandLine.Script(repository, "client", script)])
        {
            start.ArgumentList.Add(word);
        }

        using var tool = Process.Start(start).ShouldNotBeNull();
        while (!File.Exists(repository.PathOf("ready")) && !tool.HasExited)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(20), TestContext.Current.CancellationToken);
        }

        CaughtSignals.Of(tool.Id).ShouldContain(signal);

        // Act
        using var kill = Process.Start("/bin/kill", ["-s", signal, tool.Id.ToString(System.Globalization.CultureInfo.InvariantCulture)]);
        await kill.WaitForExitAsync(TestContext.Current.CancellationToken);
        repository.Write("signaled", string.Empty);
        await tool.WaitForExitAsync(TestContext.Current.CancellationToken);

        // Assert
        tool.ExitCode.ShouldBe(expected);
    }
}
