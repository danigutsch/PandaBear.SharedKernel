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
    public async Task CreateSchemaSql_builds_the_tables_that_initialization_builds()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var initialized = PostgreSqlEventStoreTestsHelpers.CreateOptions();
        var frozen = PostgreSqlEventStoreTestsHelpers.CreateOptions();
        await using var dataSource = NpgsqlDataSource.Create(ConnectionString);
        await PostgreSqlEventSourcingSchema.Initialize(dataSource, initialized, ct);

        // Act
        await using (var migration = dataSource.CreateCommand(PostgreSqlEventSourcingSchema.CreateSchemaSql(frozen)))
        {
            _ = await migration.ExecuteNonQueryAsync(ct);
        }

        // Assert
        var frozenColumns = await PostgreSqlEventSourcingCatalog.ReadColumns(dataSource, frozen.Schema, ct);
        frozenColumns.ShouldNotBeEmpty();
        frozenColumns.ShouldBe(await PostgreSqlEventSourcingCatalog.ReadColumns(dataSource, initialized.Schema, ct));
        var frozenConstraints = await PostgreSqlEventSourcingCatalog.ReadConstraints(dataSource, frozen.Schema, ct);
        var initializedConstraints = await PostgreSqlEventSourcingCatalog.ReadConstraints(dataSource, initialized.Schema, ct);
        frozenConstraints.Select(item => item.Replace(frozen.Schema, "<schema>", StringComparison.Ordinal))
            .ShouldBe(initializedConstraints.Select(item => item.Replace(initialized.Schema, "<schema>", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task Stores_run_on_the_frozen_schema_and_initialization_leaves_it_unchanged()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var options = PostgreSqlEventStoreTestsHelpers.CreateOptions();
        await using var dataSource = NpgsqlDataSource.Create(ConnectionString);
        await using (var migration = dataSource.CreateCommand(PostgreSqlEventSourcingSchema.CreateSchemaSql(options)))
        {
            _ = await migration.ExecuteNonQueryAsync(ct);
        }

        var columnsBefore = await PostgreSqlEventSourcingCatalog.ReadColumns(dataSource, options.Schema, ct);
        await using var store = new PostgreSqlEventStore(dataSource, new TestEventSerializer(), options);
        var stream = StreamId.From("frozen-schema-stream");

        // Act
        var appended = await store.Append(stream, ExpectedStreamRevision.NoStream, [new TestEvent("created")], ct);
        await store.Initialize(ct);
        var loaded = await store.Load(stream, afterRevision: null, ct);
        var columnsAfter = await PostgreSqlEventSourcingCatalog.ReadColumns(dataSource, options.Schema, ct);

        // Assert
        loaded.ShouldHaveSingleItem().ShouldBe(appended.ShouldHaveSingleItem());
        columnsAfter.ShouldBe(columnsBefore);
    }
}
