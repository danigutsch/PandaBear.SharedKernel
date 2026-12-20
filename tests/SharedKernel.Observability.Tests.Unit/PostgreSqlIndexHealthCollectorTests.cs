using Npgsql;
using SharedKernel.Observability.Npgsql;
using SharedKernel.Testing;

namespace SharedKernel.Observability.Tests.Unit;

/// <summary>Unit tests for <see cref="PostgreSqlIndexHealthCollector"/> argument validation and cancellation.</summary>
[TestScope(TestScope.Unit)]
[Trait(TestTraits.ComponentName, TestTraits.PostgreSqlObservabilityComponent)]
public sealed class PostgreSqlIndexHealthCollectorTests
{
    [Fact]
    public void Constructor_rejects_a_zero_command_timeout()
    {
        // Arrange
        using var dataSource = NpgsqlDataSource.Create("Host=localhost;Database=postgres");
        Action createCollector = () => _ = new PostgreSqlIndexHealthCollector(dataSource, TimeSpan.Zero);

        // Act
        var exception = createCollector.ShouldThrow<ArgumentOutOfRangeException>();

        // Assert
        exception.ParamName.ShouldBe("commandTimeout");
    }

    [Fact]
    public void Constructor_rejects_a_command_timeout_above_five_minutes()
    {
        // Arrange
        using var dataSource = NpgsqlDataSource.Create("Host=localhost;Database=postgres");
        Action createCollector = () => _ = new PostgreSqlIndexHealthCollector(
            dataSource,
            TimeSpan.FromMinutes(5).Add(TimeSpan.FromSeconds(1)));

        // Act
        var exception = createCollector.ShouldThrow<ArgumentOutOfRangeException>();

        // Assert
        exception.ParamName.ShouldBe("commandTimeout");
    }

    [Fact]
    public async Task Collect_rethrows_cooperative_cancellation()
    {
        // Arrange
        using var dataSource = NpgsqlDataSource.Create("Host=localhost;Database=postgres");
        var collector = new PostgreSqlIndexHealthCollector(dataSource);
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        Func<Task> collect = async () => await collector.Collect(cancellation.Token).AsTask();

        // Act
        var exception = await collect.ShouldThrow<OperationCanceledException>();

        // Assert
        exception.CancellationToken.ShouldBe(cancellation.Token);
    }

    [Fact]
    public async Task Collect_returns_unavailable_without_assessments_when_the_database_is_unreachable()
    {
        // Arrange
        using var dataSource = NpgsqlDataSource.Create(
            "Host=127.0.0.1;Port=1;Database=postgres;Username=monitor;Password=test-only;Timeout=1");
        var collector = new PostgreSqlIndexHealthCollector(dataSource, TimeSpan.FromSeconds(1));

        // Act
        var result = await collector.Collect(TestContext.Current.CancellationToken);

        // Assert
        result.Outcome.ShouldBe(PostgreSqlIndexHealthCollectionOutcome.Unavailable);
        result.Assessments.ShouldBeEmpty();
    }
}
