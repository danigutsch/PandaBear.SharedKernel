namespace SharedKernel.EventSourcing.Npgsql.Tests.Integration;

/// <summary>Tests appends that break a rule which the host added to its database.</summary>
/// <param name="fixture">The shared PostgreSQL test server fixture that supplies the per-test database.</param>
public sealed class PostgreSqlEventStoreAppendRuleTests(PostgreSqlTestServerFixture fixture)
    : PostgreSqlDatabaseTestBase(fixture)
{
    [Fact]
    public async Task Append_that_breaks_a_unique_rule_of_the_host_reports_that_rule()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var options = PostgreSqlEventStoreTestsHelpers.CreateOptions();
        await using var dataSource = NpgsqlDataSource.Create(ConnectionString);
        await using var store = new PostgreSqlEventStore(dataSource, new TestEventSerializer(), options);
        await PostgreSqlEventStoreTestsHelpers.CreateSchema(ConnectionString, options, ct);
        await using var rule = dataSource.CreateCommand(
            $"CREATE UNIQUE INDEX ux_host_payload ON \"{options.Schema}\".events (payload_json);");
        _ = await rule.ExecuteNonQueryAsync(ct);
        await store.Append(StreamId.From("first"), ExpectedStreamRevision.NoStream, [new TestEvent("taken")], ct);
        var second = StreamId.From("second");

        // Act
        var exception = await ShouldAssertionExtensions.ShouldThrow<PostgresException>((Func<Task>)(async () =>
            await store.Append(second, ExpectedStreamRevision.NoStream, [new TestEvent("taken")], ct).AsTask()));
        var stored = await store.Load(second, afterRevision: null, ct);

        // Assert
        exception.SqlState.ShouldBe(PostgresErrorCodes.UniqueViolation);
        exception.ConstraintName.ShouldBe("ux_host_payload");
        stored.ShouldBeEmpty();
    }
}
