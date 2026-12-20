using SharedKernel.Processes;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Checks ownership-scoped cleanup following an interrupted or failed native process.</summary>
public sealed class HomeAssistantPodmanTests
{
    [Fact]
    public async Task Cancellation_uses_a_fresh_token_to_clean_the_owned_container()
    {
        // Arrange
        using var stopped = new CancellationTokenSource();
        await stopped.CancelAsync();
        var calls = new List<string>();
        var engine = new HomeAssistantPodman("/podman", (start, input, ct) =>
        {
            calls.Add(start.ArgumentList[1]);
            ct.ThrowIfCancellationRequested();
            return Task.FromResult(new CapturedProcessOutput(0, default, ""));
        });

        // Act
        Func<Task> run = async () => await engine.Check([], default, HomeAssistantValidators.Http, stopped.Token);

        // Assert
        await run.ShouldThrow<OperationCanceledException>();
        calls.ShouldBe(["run", "rm"]);
    }

    [Theory]
    [InlineData(true, 0, false)]
    [InlineData(false, 125, false)]
    [InlineData(false, 0, true)]
    public async Task Timeouts_and_failed_cleanup_cannot_supply_a_native_acceptance(bool timeout, int cleanupExit, bool cleanupThrows)
    {
        // Arrange
        var calls = new List<string>();
        var engine = new HomeAssistantPodman("/podman", (start, input, ct) =>
        {
            calls.Add(start.ArgumentList[1]);
            if (calls.Count == 1 && timeout)
            {
                throw new TimeoutException();
            }
            if (calls.Count == 2 && cleanupThrows)
            {
                throw new IOException();
            }
            return Task.FromResult(calls.Count == 1 ? new CapturedProcessOutput(0, "Home Assistant HTTP storage schema accepted the input"u8.ToArray(), "") : new(cleanupExit, default, ""));
        });

        // Act
        var result = await engine.Check([], default, HomeAssistantValidators.Http, TestContext.Current.CancellationToken);

        // Assert
        result.ShouldBe(SmokeVerdict.Unproven("validator unavailable"));
        calls.ShouldBe(["run", "rm"]);
    }
}
