using System.Text;
using static SharedKernel.Secrets.Tool.Tests.Component.SecretsToolHarness;

namespace SharedKernel.Secrets.Tool.Tests.Component;

/// <summary>Tests <c>encrypt</c> with a fake sops.</summary>
[Trait(TestTraitNames.CapabilityName, "Secrets")]
public sealed class EncryptCommandTests
{
    [Fact]
    public async Task Without_force_it_previews_without_reading_standard_input_or_running_anything()
    {
        // Arrange
        using var repository = SecretsToolScenario.WithTwoRecipients();
        var runner = ScriptedToolRunner.Unused();

        // Act
        var run = await repository.RunWithInput(runner, "PLAINTEXT", "encrypt", "secrets/app.sops.yaml");

        // Assert
        run.ShouldSucceed();
        run.Output.ShouldContain("Preview: would encrypt standard input to secrets/app.sops.yaml for 2 recipients", StringComparison.Ordinal);
        runner.Requests.ShouldBeEmpty();
        File.Exists(repository.PathOf("secrets/app.sops.yaml")).ShouldBeFalse();
    }

    [Fact]
    public async Task With_force_it_encrypts_standard_input_to_the_rule_recipients_and_creates_the_file()
    {
        // Arrange
        using var repository = SecretsToolScenario.WithTwoRecipients();
        var runner = new ScriptedToolRunner(_ => ScriptedToolRunner.Result(0, TestRecipients.Yaml([TestRecipients.First, TestRecipients.Second])));

        // Act
        var run = await repository.RunWithInput(runner, "password: hunter2", "encrypt", "secrets/app.sops.yaml", "--force");

        // Assert
        run.ShouldSucceed();
        run.Output.ShouldContain("Encrypted secrets/app.sops.yaml to 2 recipients.", StringComparison.Ordinal);
        var request = runner.Requests.ShouldHaveSingleItem();
        request.Executable.ShouldBe("/fake/sops");
        request.Arguments.ShouldBe(["--config", "/dev/null", "encrypt", "--age", $"{TestRecipients.Second},{TestRecipients.First}", "--input-type", "yaml", "--output-type", "yaml", "/dev/stdin"]);
        request.Arguments.ShouldNotContain("password: hunter2");
        request.Environment.Keys.ToArray().ShouldBe(["HOME"]);
        Encoding.UTF8.GetString(runner.Inputs.ShouldHaveSingleItem()).ShouldBe("password: hunter2");
        File.Exists(repository.PathOf("secrets/app.sops.yaml")).ShouldBeTrue();
        var visible = run.Output + run.Error;
        visible.ShouldNotContain("hunter2", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_file_no_rule_matches_is_refused()
    {
        // Arrange
        using var repository = SecretsToolScenario.WithTwoRecipients();

        // Act
        var run = await repository.Run("encrypt", "other/app.sops.yaml", "--force");

        // Assert
        run.ShouldFail(2, "No creation rule matches this file.");
    }

    [Fact]
    public async Task An_existing_file_is_never_overwritten()
    {
        // Arrange
        using var repository = SecretsToolScenario.WithTwoRecipients();
        repository.Write("secrets/app.sops.yaml", "existing");
        var runner = ScriptedToolRunner.Unused();

        // Act
        var run = await repository.RunWithInput(runner, "x", "encrypt", "secrets/app.sops.yaml", "--force");

        // Assert
        run.ShouldFail(2, "never overwrites");
        var written = await File.ReadAllTextAsync(repository.PathOf("secrets/app.sops.yaml"), TestContext.Current.CancellationToken);
        written.ShouldBe("existing");
    }

    [Theory]
    [InlineData("secrets/app.sops.env")]
    [InlineData("secrets/app.yaml")]
    [InlineData("../app.sops.yaml")]
    public async Task A_file_that_cannot_be_encrypted_is_refused(string file)
    {
        // Arrange
        using var repository = SecretsToolScenario.Configured(TestRecipients.Config(1, TestRecipients.First).Replace("^secrets/", ".", StringComparison.Ordinal));

        // Act
        var run = await repository.Run("encrypt", file, "--force");

        // Assert
        run.ExitCode.ShouldBe(2);
    }

    [Fact]
    public async Task Empty_standard_input_is_refused_and_nothing_is_created()
    {
        // Arrange
        using var repository = SecretsToolScenario.WithTwoRecipients();

        // Act
        var run = await repository.RunWithInput(ScriptedToolRunner.Unused(), string.Empty, "encrypt", "secrets/app.sops.yaml", "--force");

        // Assert
        run.ShouldFail(2, "Standard input must hold");
        Directory.Exists(repository.PathOf("secrets")).ShouldBeFalse();
    }

    [Fact]
    public async Task A_failing_sops_creates_no_file()
    {
        // Arrange
        using var repository = SecretsToolScenario.WithTwoRecipients();

        // Act
        var run = await repository.RunWithInput(ScriptedToolRunner.Failing(1, "yaml: PRIVATE"), "x: y", "encrypt", "secrets/app.sops.yaml", "--force");

        // Assert
        run.ShouldFail(2, "sops could not encrypt the content (exit code 1)");
        run.Error.ShouldNotContain("PRIVATE", StringComparison.Ordinal);
        File.Exists(repository.PathOf("secrets/app.sops.yaml")).ShouldBeFalse();
    }

    [Fact]
    public async Task A_result_that_does_not_carry_exactly_the_rule_recipients_is_removed_and_fails()
    {
        // Arrange
        using var repository = SecretsToolScenario.WithTwoRecipients();
        var runner = new ScriptedToolRunner(_ => ScriptedToolRunner.Result(0, TestRecipients.Yaml([TestRecipients.First])));

        // Act
        var run = await repository.RunWithInput(runner, "x: y", "encrypt", "secrets/app.sops.yaml", "--force");

        // Assert
        run.ShouldFail(2, "does not carry exactly the rule's recipients");
        File.Exists(repository.PathOf("secrets/app.sops.yaml")).ShouldBeFalse();
    }

    [Fact]
    public async Task A_missing_sops_is_a_failure()
    {
        // Arrange
        using var repository = SecretsToolScenario.WithTwoRecipients();

        // Act
        var run = await Run(repository.Root, ScriptedToolRunner.Unused(), ResolveNone, Encoding.UTF8.GetBytes("x: y"), null, "encrypt", "secrets/app.sops.yaml", "--root", repository.Root, "--force");

        // Assert
        run.ShouldFail(2, "sops was not found on PATH.");
    }

    [Fact]
    public async Task JSON_files_are_encrypted_with_the_JSON_types()
    {
        // Arrange
        using var repository = SecretsToolScenario.WithTwoRecipients();
        var runner = new ScriptedToolRunner(_ => ScriptedToolRunner.Result(0, TestRecipients.Json([TestRecipients.First, TestRecipients.Second])));

        // Act
        var run = await repository.RunWithInput(runner, "{}", "encrypt", "secrets/app.sops.json", "--force");

        // Assert
        run.ShouldSucceed();
        runner.Requests.ShouldHaveSingleItem().Arguments.ShouldContain("json");
    }
}
