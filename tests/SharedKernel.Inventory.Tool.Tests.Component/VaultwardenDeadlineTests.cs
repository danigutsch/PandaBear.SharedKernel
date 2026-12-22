namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves that a server that never answers ends the run at the deadline with a message, and that the transport is disposed exactly once.</summary>
public sealed class VaultwardenDeadlineTests
{
    [Theory]
    [InlineData("plan")]
    [InlineData("verify")]
    [InlineData("apply")]
    public async Task A_server_that_never_answers_ends_the_run_at_the_deadline_with_a_message(string verb)
    {
        // Arrange
        using var f = new VaultwardenFixture { Hang = true, Deadline = TimeSpan.FromMilliseconds(300) };
        var started = System.Diagnostics.Stopwatch.StartNew();

        // Act
        await f.Expect(verb, 2, "The server did not confirm the declared state.\n");

        // Assert
        started.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(30));
        f.Server.Writes.ShouldBeEmpty();
    }

    [Fact]
    public async Task The_transport_is_disposed_exactly_once()
    {
        // Arrange
        using var f = new VaultwardenFixture();

        // Act, Assert
        var applyRun = await f.Run("apply");
        applyRun.ExitCode.ShouldBe(0);
        f.TransportDisposals.ShouldBe(f.Transports);
    }
}
