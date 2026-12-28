namespace SharedKernel.Npgsql.Tests;

/// <summary>Tests that a pool prepares a template database once and leases copies of it.</summary>
/// <param name="fixture">The shared PostgreSQL test server fixture that leases the bootstrap databases.</param>
public sealed class PostgreSqlTestDatabasePoolTemplateTests(PostgreSqlTestServerFixture fixture)
{
    [Fact]
    public async Task Two_databases_from_one_template_hold_its_schema_and_the_preparation_ran_once()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await using var bootstrap = await fixture.CreateDatabase(ct);
        await using var pool = new PostgreSqlTestDatabasePool(bootstrap.ConnectionString);
        var preparations = 0;
        var template = new PostgreSqlTestDatabaseTemplate(async (connectionString, token) =>
        {
            _ = Interlocked.Increment(ref preparations);
            await PostgreSqlTemplateTestMigrations.Migrate(connectionString, "migrated", token);
        });

        // Act
        var leases = await Task.WhenAll(pool.Create(template, ct), pool.Create(template, ct));
        await using var first = leases[0];
        await using var second = leases[1];
        await PostgreSqlTemplateTestMigrations.Update(first.DataSource, "changed", ct);
        var firstValue = await PostgreSqlTestServerFixtureTestQueries.ReadOwnedValue(first.DataSource, ct);
        var secondValue = await PostgreSqlTestServerFixtureTestQueries.ReadOwnedValue(second.DataSource, ct);

        // Assert
        preparations.ShouldBe(1);
        first.DatabaseName.ShouldNotBe(second.DatabaseName);
        firstValue.ShouldBe("changed");
        secondValue.ShouldBe("migrated", "a copy must not see what another copy wrote");
    }

    [Fact]
    public async Task A_database_is_created_right_after_the_template_was_prepared_with_the_unpooled_connection_string()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await using var bootstrap = await fixture.CreateDatabase(ct);
        await using var pool = new PostgreSqlTestDatabasePool(bootstrap.ConnectionString);
        string? prepared = null;
        var template = new PostgreSqlTestDatabaseTemplate(async (connectionString, token) =>
        {
            prepared = connectionString;
            await PostgreSqlTemplateTestMigrations.Migrate(connectionString, "migrated", token);
        });

        // Act
        await using var lease = await pool.Create(template, ct);
        var value = await PostgreSqlTestServerFixtureTestQueries.ReadOwnedValue(lease.DataSource, ct);

        // Assert
        value.ShouldBe("migrated");
        var builder = new NpgsqlConnectionStringBuilder(prepared);
        builder.Pooling.ShouldBeFalse();
        builder.Database.ShouldNotBe(lease.DatabaseName);
        new NpgsqlConnectionStringBuilder(lease.ConnectionString).Pooling.ShouldBeTrue();
    }

    [Fact]
    public async Task A_session_that_the_preparation_left_open_does_not_block_the_copy()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await using var bootstrap = await fixture.CreateDatabase(ct);
        await using var pool = new PostgreSqlTestDatabasePool(bootstrap.ConnectionString);
        await using var leaked = new PooledSessionLeak();
        var template = new PostgreSqlTestDatabaseTemplate(async (connectionString, token) => await leaked.Migrate(connectionString, "migrated", token));

        // Act
        await using var lease = await pool.Create(template, ct);
        var value = await PostgreSqlTestServerFixtureTestQueries.ReadOwnedValue(lease.DataSource, ct);

        // Assert
        value.ShouldBe("migrated");
    }

    [Fact]
    public async Task A_prepared_template_refuses_connections_so_that_nothing_changes_it_afterwards()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await using var bootstrap = await fixture.CreateDatabase(ct);
        await using var pool = new PostgreSqlTestDatabasePool(bootstrap.ConnectionString);
        string? prepared = null;
        var template = new PostgreSqlTestDatabaseTemplate(async (connectionString, token) =>
        {
            prepared = connectionString;
            await PostgreSqlTemplateTestMigrations.Migrate(connectionString, "migrated", token);
        });
        await using var lease = await pool.Create(template, ct);

        // Act
        Func<Task> connect = async () => await PostgreSqlTemplateTestMigrations.Migrate(prepared!, "again", ct);

        // Assert
        var refused = await connect.ShouldThrow<PostgresException>();
        refused.SqlState.ShouldBe(PostgresErrorCodes.ObjectNotInPrerequisiteState);
    }

    [Fact]
    public async Task A_failed_preparation_drops_the_template_and_the_next_create_prepares_again()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await using var bootstrap = await fixture.CreateDatabase(ct);
        await using var pool = new PostgreSqlTestDatabasePool(bootstrap.ConnectionString);
        var preparations = 0;
        string? failedTemplateDatabase = null;
        var template = new PostgreSqlTestDatabaseTemplate(async (connectionString, token) =>
        {
            if (Interlocked.Increment(ref preparations) == 1)
            {
                failedTemplateDatabase = new NpgsqlConnectionStringBuilder(connectionString).Database;
                throw new InvalidOperationException("The migration failed.");
            }

            await PostgreSqlTemplateTestMigrations.Migrate(connectionString, "migrated", token);
        });

        // Act
        Func<Task> create = async () => await pool.Create(template, ct);
        var failure = await create.ShouldThrow<InvalidOperationException>();
        var ownedAfterFailure = pool.OwnedDatabaseNames;
        var failedTemplateExists = await fixture.DatabaseExists(failedTemplateDatabase!, ct);
        await using var lease = await pool.Create(template, ct);
        var value = await PostgreSqlTestServerFixtureTestQueries.ReadOwnedValue(lease.DataSource, ct);

        // Assert
        failure.Message.ShouldBe("The migration failed.");
        ownedAfterFailure.ShouldBeEmpty();
        failedTemplateExists.ShouldBeFalse();
        preparations.ShouldBe(2);
        value.ShouldBe("migrated");
    }

    [Fact]
    public async Task Each_template_is_prepared_into_a_database_of_its_own()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await using var bootstrap = await fixture.CreateDatabase(ct);
        await using var pool = new PostgreSqlTestDatabasePool(bootstrap.ConnectionString);
        var orders = new PostgreSqlTestDatabaseTemplate(static async (connectionString, token) => await PostgreSqlTemplateTestMigrations.Migrate(connectionString, "orders", token));
        var billing = new PostgreSqlTestDatabaseTemplate(static async (connectionString, token) => await PostgreSqlTemplateTestMigrations.Migrate(connectionString, "billing", token));

        // Act
        await using var ordersLease = await pool.Create(orders, ct);
        await using var billingLease = await pool.Create(billing, ct);
        await using var emptyLease = await pool.Create(ct);
        var ordersValue = await PostgreSqlTestServerFixtureTestQueries.ReadOwnedValue(ordersLease.DataSource, ct);
        var billingValue = await PostgreSqlTestServerFixtureTestQueries.ReadOwnedValue(billingLease.DataSource, ct);
        Func<Task> readEmpty = async () => await PostgreSqlTestServerFixtureTestQueries.ReadOwnedValue(emptyLease.DataSource, ct);

        // Assert
        ordersValue.ShouldBe("orders");
        billingValue.ShouldBe("billing");
        var missingTable = await readEmpty.ShouldThrow<PostgresException>();
        missingTable.SqlState.ShouldBe(PostgresErrorCodes.UndefinedTable);
    }

    [Fact]
    public async Task Disposal_drops_the_template_database_with_the_outstanding_copies()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await using var bootstrap = await fixture.CreateDatabase(ct);
        await using var pool = new PostgreSqlTestDatabasePool(bootstrap.ConnectionString);
        var template = new PostgreSqlTestDatabaseTemplate(static async (connectionString, token) => await PostgreSqlTemplateTestMigrations.Migrate(connectionString, "migrated", token));
        await using var lease = await pool.Create(template, ct);
        var owned = pool.OwnedDatabaseNames;

        // Act
        await pool.DisposeAsync();
        var remaining = new List<string>();
        foreach (var name in owned)
        {
            if (await fixture.DatabaseExists(name, ct))
            {
                remaining.Add(name);
            }
        }

        // Assert
        owned.Count.ShouldBe(2, "the pool owns the template database and the copy");
        remaining.ShouldBeEmpty();
        pool.OwnedDatabaseNames.ShouldBeEmpty();
    }

    [Fact]
    public async Task Missing_arguments_are_rejected_without_resolving_the_server()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var resolutions = 0;
        await using var pool = new PostgreSqlTestDatabasePool(_ =>
        {
            resolutions++;
            return Task.FromResult("Host=localhost");
        });
        Func<Task> create = async () => await pool.Create(null!, ct);
        Action construct = () => _ = new PostgreSqlTestDatabaseTemplate(null!);

        // Act, Assert
        _ = await create.ShouldThrow<ArgumentNullException>();
        _ = construct.ShouldThrow<ArgumentNullException>();
        resolutions.ShouldBe(0);
    }
}
