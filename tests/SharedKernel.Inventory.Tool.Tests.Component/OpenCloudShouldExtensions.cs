namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Assertions for an <c>opencloud</c> command that refused to start.</summary>
internal static class OpenCloudShouldExtensions
{
    /// <summary>Verifies that the command exited with code 2 before it sent any request.</summary>
    /// <param name="run">The recorded command outcome.</param>
    /// <param name="server">The service that must not have been contacted.</param>
    public static void ShouldBeRefusedBeforeAnyRequest(this CommandRun run, FakeOpenCloud server)
    {
        run.ExitCode.ShouldBe(2);
        server.Requests.ShouldBeEmpty();
    }

    /// <summary>Verifies that the command exited with code 2 before it ran a switch command or sent any request.</summary>
    /// <param name="run">The recorded command outcome.</param>
    /// <param name="fixture">The fixture whose switch and service must be untouched.</param>
    public static void ShouldBeRefusedBeforeSwitching(this CommandRun run, OpenCloudFixture fixture)
    {
        run.ExitCode.ShouldBe(2);
        fixture.Switch.Steps.ShouldBeEmpty();
        fixture.Server.Requests.ShouldBeEmpty();
    }
}
