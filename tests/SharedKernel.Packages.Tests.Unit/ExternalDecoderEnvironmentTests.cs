using static SharedKernel.Packages.Tests.Unit.ExternalSamples;

namespace SharedKernel.Packages.Tests.Unit;

/// <summary>Tests which environment the external decoding programs inherit.</summary>
[Trait(TestTraitNames.CapabilityName, "Packages")]
[Collection(DecoderEnvironmentGroup.Name)]
public sealed class ExternalDecoderEnvironmentTests
{
    [Theory]
    [InlineData("GITHUB_TOKEN")]
    [InlineData("FORGEJO_TOKEN")]
    [InlineData("XZ_DEFAULTS")]
    [InlineData("XZ_OPT")]
    [InlineData("BZIP2")]
    [InlineData("BZIP")]
    public async Task A_decoder_inherits_no_forge_token_and_no_option_variable(string name)
    {
        // Arrange
        using var variable = new EnvironmentVariableScope(name, "inherited");
        using var scenario = new ExternalsScenario();
        scenario.Archive("tool", Xz, new string('0', 64));

        // Act
        await scenario.Apply();

        // Assert
        var environment = scenario.Decoder.Runs.ShouldHaveSingleItem().StartInfo.Environment;
        environment.Keys.ShouldNotContain(name);
        environment["LC_ALL"].ShouldBe("C");
    }
}
