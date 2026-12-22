namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Assertions for an <c>opencloud</c> command that refused to start.</summary>
internal static class OpenCloudShouldExtensions
{
    /// <summary>Verifies that minting was refused as invalid before any credential, command or request was used, and that nothing secret was printed.</summary>
    /// <param name="run">The recorded command outcome.</param>
    /// <param name="fixture">The fixture whose credential reads, switch and service must be untouched.</param>
    public static void ShouldBeRefusedAsInvalid(this ScreenedRun run, OpenCloudFixture fixture)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(fixture);
        run.ShouldNotLeakSecrets();
        run.ExitCode.ShouldBe(2);
        run.Error.ShouldContain("Invalid OpenCloud token declaration", StringComparison.Ordinal);
        fixture.Reads.ShouldBeEmpty();
        fixture.Switch.Steps.ShouldBeEmpty();
        fixture.Server.Requests.ShouldBeEmpty();
    }

    /// <summary>Verifies that the command exited with code 2 before it sent any request.</summary>
    /// <param name="run">The recorded command outcome.</param>
    /// <param name="server">The service that must not have been contacted.</param>
    public static void ShouldBeRefusedBeforeAnyRequest(this ScreenedRun run, FakeOpenCloud server)
    {
        run.ExitCode.ShouldBe(2);
        server.Requests.ShouldBeEmpty();
    }

    /// <summary>Verifies that the command exited with code 2 before it ran a switch command or sent any request.</summary>
    /// <param name="run">The recorded command outcome.</param>
    /// <param name="fixture">The fixture whose switch and service must be untouched.</param>
    public static void ShouldBeRefusedBeforeSwitching(this ScreenedRun run, OpenCloudFixture fixture)
    {
        run.ExitCode.ShouldBe(2);
        fixture.Switch.Steps.ShouldBeEmpty();
        fixture.Server.Requests.ShouldBeEmpty();
    }
}
