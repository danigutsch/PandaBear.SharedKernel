namespace SharedKernel.EventSourcing.Npgsql.Tests.Integration;

/// <summary>Verifies the event-sourcing DDL that a host freezes into its own migration.</summary>
/// <param name="fixture">The shared PostgreSQL server fixture.</param>
public sealed class PostgreSqlEventSourcingSchemaTests(PostgreSqlTestServerFixture fixture)
    : PostgreSqlDatabaseTestBase(fixture)
{
    [Fact]
    public void CreateSchemaSql_qualifies_every_object_with_the_configured_schema()
    {
        // Arrange
        var options = new PostgreSqlEventSourcingOptions { Schema = "orders_events" };

        // Act
        var sql = PostgreSqlEventSourcingSchema.CreateSchemaSql(options);

        // Assert
        sql.ShouldContain("CREATE SCHEMA IF NOT EXISTS \"orders_events\";", StringComparison.Ordinal);
        sql.ShouldContain("CREATE TABLE IF NOT EXISTS \"orders_events\".event_streams", StringComparison.Ordinal);
        sql.ShouldContain("CREATE TABLE IF NOT EXISTS \"orders_events\".events", StringComparison.Ordinal);
        sql.ShouldContain("CREATE TABLE IF NOT EXISTS \"orders_events\".projection_checkpoints", StringComparison.Ordinal);
    }

    [Fact]
    public void CreateSchemaSql_uses_the_default_schema_without_options()
    {
        // Arrange
        var defaultSchema = new PostgreSqlEventSourcingOptions().Schema;

        // Act
        var sql = PostgreSqlEventSourcingSchema.CreateSchemaSql(options: null);

        // Assert
        sql.ShouldContain($"CREATE SCHEMA IF NOT EXISTS \"{defaultSchema}\";", StringComparison.Ordinal);
    }

    [Fact]
    public void CreateSchemaSql_refuses_a_schema_that_is_not_an_unquoted_identifier()
    {
        // Arrange
        var options = new PostgreSqlEventSourcingOptions { Schema = "events;drop" };
        Func<object?> create = () => PostgreSqlEventSourcingSchema.CreateSchemaSql(options);

        // Act
        var exception = create.ShouldThrow<ArgumentException>();

        // Assert
        exception.ParamName.ShouldBe("options");
    }

    [Fact]
    public async Task CreateSchemaSql_can_run_twice_without_changing_the_tables()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var options = PostgreSqlEventStoreTestsHelpers.CreateOptions();
        await using var dataSource = NpgsqlDataSource.Create(ConnectionString);
        await PostgreSqlEventStoreTestsHelpers.CreateSchema(ConnectionString, options, ct);
        var columnsBefore = await PostgreSqlEventSourcingCatalog.ReadColumns(dataSource, options.Schema, ct);
        var constraintsBefore = await PostgreSqlEventSourcingCatalog.ReadConstraints(dataSource, options.Schema, ct);

        // Act
        await PostgreSqlEventStoreTestsHelpers.CreateSchema(ConnectionString, options, ct);
        var columnsAfter = await PostgreSqlEventSourcingCatalog.ReadColumns(dataSource, options.Schema, ct);
        var constraintsAfter = await PostgreSqlEventSourcingCatalog.ReadConstraints(dataSource, options.Schema, ct);

        // Assert
        columnsBefore.ShouldNotBeEmpty();
        columnsAfter.ShouldBe(columnsBefore);
        constraintsAfter.ShouldBe(constraintsBefore);
    }

    [Fact]
    public async Task Stores_run_on_the_migrated_schema_and_leave_it_unchanged()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var options = PostgreSqlEventStoreTestsHelpers.CreateOptions();
        await PostgreSqlEventStoreTestsHelpers.CreateSchema(ConnectionString, options, ct);
        await using var dataSource = NpgsqlDataSource.Create(ConnectionString);
        var columnsBefore = await PostgreSqlEventSourcingCatalog.ReadColumns(dataSource, options.Schema, ct);
        await using var store = new PostgreSqlEventStore(dataSource, new TestEventSerializer(), options);
        var stream = StreamId.From("migrated-schema-stream");

        // Act
        var appended = await store.Append(stream, ExpectedStreamRevision.NoStream, [new TestEvent("created")], ct);
        var loaded = await store.Load(stream, afterRevision: null, ct);
        var columnsAfter = await PostgreSqlEventSourcingCatalog.ReadColumns(dataSource, options.Schema, ct);

        // Assert
        loaded.ShouldHaveSingleItem().ShouldBe(appended.ShouldHaveSingleItem());
        columnsAfter.ShouldBe(columnsBefore);
    }

    [Fact]
    public void DropSchemaSql_qualifies_every_object_with_the_configured_schema()
    {
        // Arrange
        var options = new PostgreSqlEventSourcingOptions { Schema = "orders_events" };

        // Act
        var sql = PostgreSqlEventSourcingSchema.DropSchemaSql(options);

        // Assert
        sql.ShouldContain("DROP TABLE \"orders_events\".projection_checkpoints;", StringComparison.Ordinal);
        sql.ShouldContain("DROP TABLE \"orders_events\".events;", StringComparison.Ordinal);
        sql.ShouldContain("DROP TABLE \"orders_events\".event_streams;", StringComparison.Ordinal);
        sql.ShouldContain("DROP SCHEMA \"orders_events\";", StringComparison.Ordinal);
    }

    [Fact]
    public void DropSchemaSql_refuses_a_schema_that_is_not_an_unquoted_identifier()
    {
        // Arrange
        var options = new PostgreSqlEventSourcingOptions { Schema = "events;drop" };
        Func<object?> drop = () => PostgreSqlEventSourcingSchema.DropSchemaSql(options);

        // Act
        var exception = drop.ShouldThrow<ArgumentException>();

        // Assert
        exception.ParamName.ShouldBe("options");
    }

    [Fact]
    public async Task DropSchemaSql_removes_what_the_create_statements_created()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var options = PostgreSqlEventStoreTestsHelpers.CreateOptions();
        await using var dataSource = NpgsqlDataSource.Create(ConnectionString);
        await using (var up = dataSource.CreateCommand(PostgreSqlEventSourcingSchema.CreateSchemaSql(options)))
        {
            _ = await up.ExecuteNonQueryAsync(ct);
        }

        // Act
        await using (var down = dataSource.CreateCommand(PostgreSqlEventSourcingSchema.DropSchemaSql(options)))
        {
            _ = await down.ExecuteNonQueryAsync(ct);
        }

        // Assert
        await using var count = dataSource.CreateCommand("SELECT count(*) FROM information_schema.schemata WHERE schema_name = $1");
        count.Parameters.AddWithValue(options.Schema);
        var remaining = (long?)await count.ExecuteScalarAsync(ct);
        remaining.ShouldBe(0L);
    }
}
