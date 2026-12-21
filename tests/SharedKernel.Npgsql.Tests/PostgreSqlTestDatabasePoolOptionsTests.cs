namespace SharedKernel.Npgsql.Tests;

/// <summary>Tests that a pool's connection pool options bound and name the pools of the databases it leases.</summary>
/// <param name="fixture">The shared PostgreSQL test server fixture that leases the bootstrap databases.</param>
public sealed class PostgreSqlTestDatabasePoolOptionsTests(PostgreSqlTestServerFixture fixture)
{
    private static readonly PostgreSqlConnectionPoolOptions Bounded = new()
    {
        MaximumPoolSize = 2,
        ConnectionIdleLifetime = TimeSpan.FromSeconds(15),
        ConnectionPruningInterval = TimeSpan.FromSeconds(5),
        ApplicationName = "sk-bounded-leases",
    };

    [Fact]
    public async Task Leased_data_sources_carry_the_configured_limits_and_application_name()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await using var bootstrap = await fixture.CreateDatabase(ct);
        await using var pool = new PostgreSqlTestDatabasePool(bootstrap.ConnectionString, Bounded);
        await using var lease = await pool.Create(ct);
        await using var named = lease.CreateDataSource("named-source");

        // Act
        var leased = new NpgsqlConnectionStringBuilder(lease.ConnectionString);
        var applicationName = await PostgreSqlSessionQueries.GetApplicationName(lease.DataSource, ct);
        var namedApplicationName = await PostgreSqlSessionQueries.GetApplicationName(named, ct);

        // Assert
        leased.MaxPoolSize.ShouldBe(2);
        leased.ConnectionIdleLifetime.ShouldBe(15);
        leased.ConnectionPruningInterval.ShouldBe(5);
        leased.Database.ShouldBe(lease.DatabaseName);
        applicationName.ShouldBe("sk-bounded-leases", "pg_stat_activity must name the owner of the lease's connections");
        namedApplicationName.ShouldBe("sk-bounded-leases", "data sources the lease creates inherit its pool settings");
    }

    [Fact]
    public async Task A_leased_data_source_opens_no_more_connections_than_the_maximum_pool_size()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await using var bootstrap = await fixture.CreateDatabase(ct);
        await using var pool = new PostgreSqlTestDatabasePool(bootstrap.ConnectionString, Bounded with { ApplicationName = "sk-pool-ceiling" });
        await using var lease = await pool.Create(ct);
        await using var first = await lease.DataSource.OpenConnectionAsync(ct);
        await using var second = await lease.DataSource.OpenConnectionAsync(ct);
        using var wait = CancellationTokenSource.CreateLinkedTokenSource(ct);
        wait.CancelAfter(TimeSpan.FromSeconds(2));
        Func<Task> third = async () =>
        {
            var connection = await lease.DataSource.OpenConnectionAsync(wait.Token);
            await connection.DisposeAsync();
        };

        // Act
        _ = await third.ShouldThrowAssignableTo<Exception>();
        var open = await PostgreSqlSessionQueries.CountConnections(bootstrap.DataSource, lease.DatabaseName, ct);

        // Assert
        open.ShouldBe(2, "a full pool must make the next caller wait instead of opening another server connection");
    }

    [Fact]
    public async Task A_pool_without_options_leases_databases_with_the_default_pool_settings()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await using var bootstrap = await fixture.CreateDatabase(ct);
        await using var pool = new PostgreSqlTestDatabasePool(bootstrap.ConnectionString);
        await using var lease = await pool.Create(ct);
        var defaults = new NpgsqlConnectionStringBuilder(bootstrap.ConnectionString);

        // Act
        var leased = new NpgsqlConnectionStringBuilder(lease.ConnectionString);

        // Assert
        leased.MaxPoolSize.ShouldBe(defaults.MaxPoolSize);
        leased.ConnectionIdleLifetime.ShouldBe(defaults.ConnectionIdleLifetime);
        leased.ConnectionPruningInterval.ShouldBe(defaults.ConnectionPruningInterval);
        leased.ApplicationName.ShouldBe(defaults.ApplicationName);
    }

    [Fact]
    public async Task A_lazily_resolved_pool_applies_its_options_to_the_resolved_server()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await using var bootstrap = await fixture.CreateDatabase(ct);
        await using var pool = new PostgreSqlTestDatabasePool(_ => Task.FromResult(bootstrap.ConnectionString), Bounded);
        await using var lease = await pool.Create(ct);

        // Act
        var applicationName = await PostgreSqlSessionQueries.GetApplicationName(lease.DataSource, ct);

        // Assert
        applicationName.ShouldBe("sk-bounded-leases");
        new NpgsqlConnectionStringBuilder(lease.ConnectionString).MaxPoolSize.ShouldBe(2);
    }

    [Fact]
    public void Options_whose_idle_lifetime_is_shorter_than_the_server_pruning_interval_are_refused_before_any_database_is_leased()
    {
        // Arrange
        var options = new PostgreSqlConnectionPoolOptions { ConnectionIdleLifetime = TimeSpan.FromSeconds(5) };
        Action create = () => _ = new PostgreSqlTestDatabasePool("Host=localhost;Connection Pruning Interval=10", options);

        // Act
        var refused = create.ShouldThrow<ArgumentException>();

        // Assert
        refused.Message.ShouldContain("pruning interval", StringComparison.OrdinalIgnoreCase);
    }
}
