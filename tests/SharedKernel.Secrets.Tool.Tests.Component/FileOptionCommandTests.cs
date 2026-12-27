using static SharedKernel.Secrets.Tool.Tests.Component.SecretsToolHarness;

namespace SharedKernel.Secrets.Tool.Tests.Component;

/// <summary>Tests that every option that takes a file refuses an empty value before a command reads or runs anything.</summary>
[Trait(TestTraitNames.CapabilityName, "Secrets")]
public sealed class FileOptionCommandTests
{
    [Theory]
    [InlineData("--output", "", "keygen")]
    [InlineData("--output", " ", "keygen", "--force")]
    [InlineData("--identity", "", "identity", "check")]
    [InlineData("--identity", " ", "identity", "restore")]
    [InlineData("--identity", "", "browse")]
    [InlineData("--identity", "", "decrypt", "secrets/app.sops.yaml")]
    [InlineData("--identity", "", "edit", "secrets/app.sops.yaml")]
    [InlineData("--identity", "", "rotate", "secrets/app.sops.yaml")]
    [InlineData("--identity", "", "recipients", "update", "secrets/app.sops.yaml")]
    [InlineData("--output", "", "decrypt", "secrets/app.sops.yaml", "--identity", "/keys/id.txt", "--force")]
    [InlineData("--output", " ", "decrypt", "secrets/app.sops.yaml", "--identity", "/keys/id.txt")]
    [InlineData("--prove-with-identity", "", "recipients", "check", "secrets/app.sops.yaml")]
    [InlineData("--prove-with-identity", " ", "recipients", "check", "secrets/app.sops.yaml", "--prove-with-identity", "/keys/id.txt")]
    [InlineData("--prove-absent-identity", "", "recipients", "check", "secrets/app.sops.yaml", "--prove-with-identity", "/keys/id.txt")]
    public async Task An_empty_file_is_a_command_line_error(string option, string value, params string[] command)
    {
        // Arrange
        using var repository = SecretsToolScenario.WithOneRecipient();
        var runner = ScriptedToolRunner.Unused();

        // Act
        var run = await Run(repository.Root, runner, [.. command, option, value]);

        // Assert
        run.ShouldFail(1, option + " requires a file path.");
        runner.Requests.ShouldBeEmpty();
    }
}
