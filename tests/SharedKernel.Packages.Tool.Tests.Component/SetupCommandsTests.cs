using System.Runtime.Versioning;

namespace SharedKernel.Packages.Tool.Tests.Component;

/// <summary>Tests how <c>plan</c> and <c>apply</c> run and report the declared setup commands, with real scripts in a temporary home directory.</summary>
[Trait(TestTraitNames.CapabilityName, "Packages")]
[UnsupportedOSPlatform("windows")]
public sealed class SetupCommandsTests
{
    private const string Pending = "beforePackages: run the setup command toolchain: ~/bin/install --profile \"two words\"";

    [UnixToolsTheory]
    [InlineData("plan", Pending + "\nSetup steps pending: 1.\n0 of 0 declared packages need a change.\n")]
    [InlineData("apply", Pending + " (unprivileged)\nPreview only. Pass --execute to install.\n")]
    public async Task Without_execute_only_the_check_runs(string command, string expected)
    {
        // Arrange
        using var host = new SetupCommandsHost("touch installed\n");

        // Act
        var result = await host.Run(command);

        // Assert
        result.ShouldBe((1, expected, string.Empty));
        host.Installed.ShouldNotExistAsFile();
    }

    [UnixToolsFact]
    public async Task Execute_passes_the_arguments_unchanged_and_prints_nothing_of_the_program()
    {
        // Arrange
        using var host = new SetupCommandsHost("echo progress; echo warning >&2; test $# = 2 && test \"$2\" = 'two words' && touch installed\n");

        // Act
        var first = await host.Run("apply", "--execute");
        var second = await host.Run("plan");

        // Assert
        first.ShouldBe((0, $"{Pending}: applied\nAll 0 declared packages are installed.\n", string.Empty));
        second.ShouldBe((0, "All 0 declared packages are installed.\n", string.Empty));
    }

    [UnixToolsFact]
    public async Task A_failure_names_the_exit_code_and_the_first_error_line_without_control_characters()
    {
        // Arrange
        using var host = new SetupCommandsHost("printf 'disk \\033[31mfull\\nmore\\n' >&2; exit 4\n");

        // Act
        var (exitCode, output, error) = await host.Run("apply", "--execute");

        // Assert
        exitCode.ShouldBe(2);
        error.ShouldBe(string.Empty);
        output.ShouldBe($"{Pending}: failed: ~/bin/install failed with exit code 4. disk  [31mfull\nbeforePackages: still needed: run the setup command toolchain: ~/bin/install --profile \"two words\"\n");
    }
}
