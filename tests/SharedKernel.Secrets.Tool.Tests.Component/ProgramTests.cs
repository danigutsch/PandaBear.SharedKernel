using SharedKernel.Secrets.Review;

namespace SharedKernel.Secrets.Tool.Tests.Component;

/// <summary>Exercises the process entry before the command parser or private buffer editor takes control.</summary>
[Trait(TestTraitNames.CapabilityName, "Secrets")]
public sealed class ProgramTests
{
    [Fact]
    public async Task The_public_command_parser_accepts_the_version_request()
    {
        // Act
        int status = await Program.Main(["--version"]);

        // Assert
        status.ShouldBe(0);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task The_private_switch_requires_exact_arity_and_a_trusted_buffer_location(bool includeBuffer)
    {
        // Act
        int status = await Program.Main(includeBuffer ? [BufferEditor.Switch, "relative-buffer"] : [BufferEditor.Switch]);

        // Assert
        status.ShouldNotBe(0);
    }

    [Theory]
    [InlineData("run", 20)]
    [InlineData("verify", 2)]
    public void Only_a_run_gets_time_to_end_its_program(string command, int seconds)
    {
        // Arrange
        SecretsCommandLine environment = new(Path.GetTempPath(), new ExecutableMap(SecretsToolHarness.ResolveNone), ScriptedToolRunner.Unused(), () => Stream.Null, () => Stream.Null, static _ => null, static () => false, static () => false);

        // Act
        var configuration = Program.Configuration(environment.Create().Parse([command]));

        // Assert
        configuration.ProcessTerminationTimeout.ShouldBe(TimeSpan.FromSeconds(seconds));
    }
}
