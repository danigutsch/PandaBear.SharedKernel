namespace SharedKernel.Secrets.Tool.Tests.Component;

/// <summary>Exercises the process entry before the command parser or private buffer editor takes control.</summary>
[Trait(TestTraitNames.CapabilityName, "Secrets")]
public sealed class ProgramTests
{
    [Fact]
    public async Task The_public_command_parser_accepts_the_version_request()
    {
        int status = await Program.Main(["--version"]);

        status.ShouldBe(0);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task The_private_switch_requires_exact_arity_and_a_trusted_buffer_location(bool includeBuffer)
    {
        int status = await Program.Main(includeBuffer ? [BufferEditor.Switch, "relative-buffer"] : [BufferEditor.Switch]);

        status.ShouldNotBe(0);
    }
}
