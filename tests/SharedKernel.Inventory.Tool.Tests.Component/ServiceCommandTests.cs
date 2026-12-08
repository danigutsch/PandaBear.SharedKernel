using static SharedKernel.Inventory.Tool.Tests.Component.InventoryCommandHarness;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Exercises the review boundary for the service deployment CLI.</summary>
public sealed class ServiceCommandTests
{
    [Theory]
    [InlineData("plan")]
    [InlineData("apply")]
    [InlineData("verify")]
    public async Task Each_service_command_requires_the_approved_artifact_and_guest(string verb)
    {
        var help = await Invoke("services", verb, "--help");

        help.ExitCode.ShouldBe(0);
        help.Output.ShouldContain("--compose-file", StringComparison.Ordinal);
        help.Output.ShouldContain("--sha256", StringComparison.Ordinal);
        help.Output.ShouldContain("--host", StringComparison.Ordinal);
        help.Output.ShouldContain("--site", StringComparison.Ordinal);
    }
}
