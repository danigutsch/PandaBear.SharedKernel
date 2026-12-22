using SharedKernel.Processes;
using static SharedKernel.Secrets.Tool.Tests.Component.SecretsToolHarness;

namespace SharedKernel.Secrets.Tool.Tests.Component;

/// <summary>Tests that every command that takes <c>--root</c> refuses an empty or missing root before it reads or runs anything.</summary>
[Trait(TestTraitNames.CapabilityName, "Secrets")]
public sealed class RootOptionCommandTests
{
    [Theory]
    [InlineData("verify")]
    [InlineData("encrypt", "secrets/app.sops.yaml")]
    [InlineData("decrypt", "secrets/app.sops.yaml", "--identity", "/keys/id.txt")]
    [InlineData("edit", "secrets/app.sops.yaml")]
    [InlineData("rotate", "secrets/app.sops.yaml")]
    [InlineData("recipients", "list", "secrets/app.sops.yaml")]
    [InlineData("recipients", "check", "secrets/app.sops.yaml")]
    [InlineData("recipients", "update", "secrets/app.sops.yaml")]
    public async Task An_empty_root_is_a_parse_error_instead_of_the_current_directory(params string[] command)
    {
        // Arrange
        using var repository = SecretsToolScenario.WithOneRecipient();

        // Act
        var run = await Run(repository.Root, [.. command, "--root", ""]);

        // Assert
        run.ShouldFail(1, "--root requires a directory path.");
    }

    [Theory]
    [InlineData("verify")]
    [InlineData("encrypt", "secrets/app.sops.yaml")]
    [InlineData("decrypt", "secrets/app.sops.yaml", "--identity", "/keys/id.txt")]
    [InlineData("edit", "secrets/app.sops.yaml")]
    [InlineData("rotate", "secrets/app.sops.yaml")]
    [InlineData("recipients", "list", "secrets/app.sops.yaml")]
    [InlineData("recipients", "check", "secrets/app.sops.yaml")]
    [InlineData("recipients", "update", "secrets/app.sops.yaml")]
    public async Task A_root_that_is_not_a_directory_fails_without_running_a_program(params string[] command)
    {
        // Arrange
        using var repository = SecretsToolScenario.Unconfigured();
        var missing = repository.PathOf("missing");

        // Act
        var run = await Run(repository.Root, [.. command, "--root", "missing"]);

        // Assert
        run.ExitCode.ShouldBe(ToolExitCodes.NoResult);
        run.Output.ShouldBe(string.Empty);
        run.Error.ShouldBe("--root is not an existing directory: " + missing + "\n");
    }

    [Fact]
    public async Task A_relative_root_is_resolved_from_the_working_directory()
    {
        // Arrange
        using var repository = SecretsToolScenario.Unconfigured();
        var nested = repository.PathOf("nested");
        Directory.CreateDirectory(Path.Combine(nested, ".config"));
        await File.WriteAllTextAsync(Path.Combine(nested, ".config", "sharedkernel-secrets.json"), TestRecipients.Config(1, TestRecipients.First), TestContext.Current.CancellationToken);
        WriteFile(nested, "secrets/a.sops.yaml", TestRecipients.Yaml([TestRecipients.First]));

        // Act
        var run = await Run(repository.Root, "verify", "--root", "nested");

        // Assert
        run.ShouldSucceed();
        run.Output.ShouldContain("secrets/a.sops.yaml: labels consistent", StringComparison.Ordinal);
    }
}
