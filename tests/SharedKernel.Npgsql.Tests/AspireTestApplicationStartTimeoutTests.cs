using SharedKernel.IntegrationTesting;

namespace SharedKernel.Npgsql.Tests;

/// <summary>Tests what an AspireTestApplication reports when the application itself does not start in time, before any health wait began.</summary>
public sealed class AspireTestApplicationStartTimeoutTests
{
    /// <summary>How long a teardown may take before the test calls it hung; it outlasts the two minutes DCP may take.</summary>
    private static readonly TimeSpan TeardownBudget = TimeSpan.FromMinutes(3);

    [Fact]
    public async Task An_application_that_does_not_start_in_time_fails_with_the_state_of_each_of_its_resources()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var timeout = TimeSpan.FromSeconds(5);
        var builder = AspireTestApplication.CreateBuilder();
        ReplicatedProcess.Add(builder, "never-created", "no-line", replicas: 1, healthy: true);
        builder.Eventing.Subscribe<BeforeStartEvent>(static async (_, stop) => await Task.Delay(Timeout.InfiniteTimeSpan, stop));
        var starting = AspireTestApplication.Start(builder, ["never-created"], timeout, ct);
        Func<Task> start = async () => await starting.WaitAsync(timeout + TeardownBudget, ct);

        // Act
        var failure = await start.ShouldThrow<TimeoutException>();

        // Assert
        failure.InnerException.ShouldBeAssignableTo<OperationCanceledException>();
        failure.Message.ShouldContain("did not start within", StringComparison.Ordinal);
        failure.Message.ShouldContain("- never-created:", StringComparison.Ordinal);
    }
}
