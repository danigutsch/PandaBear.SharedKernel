namespace SharedKernel.PlaywrightMcp.Tool.Tests;

/// <summary>Tests how the tool process reacts to a termination signal.</summary>
[Trait(TestTraitNames.CategoryName, TestTraitValues.SecurityCategory)]
[Trait(TestTraitNames.ScopeName, "unit")]
public sealed class PlaywrightMcpTerminationTests
{
    [Fact]
    public async Task Termination_signal_waits_for_container_removal_before_exiting()
    {
        // Arrange
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        using var engine = new FakeDockerEngine(removalDelaySeconds: 3);
        await using var tool = PlaywrightMcpToolProcess.StartServer(engine);
        using var watchdog = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        watchdog.CancelAfter(TimeSpan.FromSeconds(60));
        await engine.WaitUntilRuntimeStarts(watchdog.Token);

        // Act
        await tool.SendTerminationSignal(watchdog.Token);
        var result = await tool.WaitForExit(watchdog.Token);

        // Assert
        result.ExitCode.ShouldBe(1);
        result.StandardOutput.ShouldBeEmpty();
        result.StandardError.ShouldBe("Error: Playwright MCP was cancelled." + Environment.NewLine);
        var log = engine.ReadLog();
        log.ShouldContain(" rm --force sharedkernel-playwright-mcp-", StringComparison.Ordinal);
        log.ShouldContain("removed", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Output_collection_ends_within_its_deadline_when_the_runtime_outlives_the_tool()
    {
        // Arrange
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        using var engine = new FakeDockerEngine(removalDelaySeconds: 0);
        await using var tool = PlaywrightMcpToolProcess.StartServer(engine);
        using var watchdog = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        watchdog.CancelAfter(TimeSpan.FromSeconds(30));
        await engine.WaitUntilRuntimeStarts(watchdog.Token);

        // Act: the runtime sleeps for 300 seconds with the tool's output streams open.
        tool.KillWithoutDescendants();
        var result = await tool.WaitForExit(watchdog.Token);

        // Assert: the streams reach their end only once the runtime is gone.
        const int killedBySignal = 128 + 9;
        result.ExitCode.ShouldBe(killedBySignal);
        result.StandardOutput.ShouldBeEmpty();
        result.StandardError.ShouldBeEmpty();
        engine.ReadLog().ShouldNotContain(" rm --force ", StringComparison.Ordinal);
    }
}
