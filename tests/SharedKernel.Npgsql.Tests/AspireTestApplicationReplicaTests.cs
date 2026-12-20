using SharedKernel.IntegrationTesting;

namespace SharedKernel.Npgsql.Tests;

/// <summary>
/// Tests an AspireTestApplication whose resource runs as two replicas (no container): it follows the log lines of each replica and stops
/// within the teardown budget, after a start that succeeds and after one that fails.
/// </summary>
public sealed class AspireTestApplicationReplicaTests
{
    /// <summary>How long a teardown may take before the test calls it hung; it outlasts the two minutes DCP may take.</summary>
    private static readonly TimeSpan TeardownBudget = TimeSpan.FromMinutes(3);

    private const string ReplicaLine = "line-from-a-replica";

    [Fact]
    public async Task An_application_with_a_replicated_resource_follows_each_replica_and_stops_within_the_teardown_budget()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var builder = AspireTestApplication.CreateBuilder();
        ReplicatedProcess.Add(builder, "replicated", ReplicaLine, replicas: 2, healthy: true);
        var application = await AspireTestApplication.Start(builder, [], TimeSpan.FromMinutes(1), ct);
        await Eventually.Succeeds(_ =>
        {
            application.GetResourceLogs("replicated")
                .Where(static line => line.Contains(ReplicaLine, StringComparison.Ordinal))
                .Select(static line => line[(line.IndexOf(ReplicaLine, StringComparison.Ordinal) + ReplicaLine.Length)..].Trim())
                .Where(static number => number.Length > 0 && number.All(char.IsAsciiDigit))
                .Distinct(StringComparer.Ordinal)
                .Count()
                .ShouldBe(2, "each of the two replicas writes the line with its own number");
            return Task.CompletedTask;
        }, TimeSpan.FromSeconds(30), ct);

        // Act
        var teardown = application.DisposeAsync().AsTask();
        var finished = await Task.WhenAny(teardown, Task.Delay(TeardownBudget, ct));

        // Assert
        finished.ShouldBeSameAs(teardown, "disposing must stop following the replicas' logs and stop the application");
        await teardown;
    }

    [Fact]
    public async Task A_replicated_resource_that_is_not_healthy_in_time_fails_with_its_replicas_lines_within_the_teardown_budget()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var builder = AspireTestApplication.CreateBuilder();
        ReplicatedProcess.Add(builder, "replicated-never-healthy", "line-before-the-timeout", replicas: 2, healthy: false);
        var starting = AspireTestApplication.Start(builder, ["replicated-never-healthy"], TimeSpan.FromSeconds(20), ct);
        Func<Task> start = async () => await starting.WaitAsync(TimeSpan.FromSeconds(20) + TeardownBudget, ct);

        // Act
        var timeout = await start.ShouldThrow<TimeoutException>();

        // Assert
        timeout.InnerException.ShouldBeAssignableTo<OperationCanceledException>(
            "the start's own health wait ran out and its teardown ended, instead of the test's bound running out on a teardown that waits");
        timeout.Message.ShouldContain("replicated-never-healthy", StringComparison.Ordinal);
        timeout.Message.ShouldContain("line-before-the-timeout", StringComparison.Ordinal);
    }
}
