using SharedKernel.Processes;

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
        var program = repository.PathOf("client");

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
            "run", "--secret", SecretsToolScenario.SecretFile + "#db.password", "--variable", "CLIENT_KEY", "--", repository.PathOf("client"));

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "No identity file");
        runner.Requests.ShouldBeEmpty();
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
        run.ShouldFail(ToolExitCodes.NoResult, "absolute path");
    }
}
