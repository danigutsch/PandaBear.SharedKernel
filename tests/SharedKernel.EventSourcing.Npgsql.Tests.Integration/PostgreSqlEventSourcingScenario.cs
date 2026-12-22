namespace SharedKernel.EventSourcing.Npgsql.Tests.Integration;

/// <summary>A migrated event-sourcing schema in its own database with an event store and a checkpoint store on it, disposed together.</summary>
internal sealed class PostgreSqlEventSourcingScenario : IAsyncDisposable
{
    private PostgreSqlEventSourcingScenario(
        PostgreSqlEventSourcingOptions options,
        PostgreSqlEventStore store,
        PostgreSqlProjectionCheckpointStore checkpoints)
    {
        Options = options;
        Store = store;
        Checkpoints = checkpoints;
    }

    /// <summary>Gets the options, whose schema name is unique to this scenario.</summary>
    public PostgreSqlEventSourcingOptions Options { get; }

    /// <summary>Gets the event store over the migrated schema.</summary>
    public PostgreSqlEventStore Store { get; }

    /// <summary>Gets the projection checkpoint store over the migrated schema.</summary>
    public PostgreSqlProjectionCheckpointStore Checkpoints { get; }

    /// <summary>Creates the schema the way a host migration does and opens both stores on it, with fresh options and the test serializer unless given.</summary>
    /// <param name="connectionString">The connection string of the per-test database.</param>
    /// <param name="options">The options to use, or null for fresh ones.</param>
    /// <param name="serializer">The event serializer to use, or null for the test serializer.</param>
    public static async Task<PostgreSqlEventSourcingScenario> Migrated(
        string connectionString,
        PostgreSqlEventSourcingOptions? options = null,
        IEventSerializer? serializer = null)
    {
        options ??= PostgreSqlEventStoreTestsHelpers.CreateOptions();
        var store = new PostgreSqlEventStore(connectionString, serializer ?? new TestEventSerializer(), options);
        var checkpoints = new PostgreSqlProjectionCheckpointStore(connectionString, options);
        await PostgreSqlEventStoreTestsHelpers.CreateSchema(connectionString, options, TestContext.Current.CancellationToken);
        return new PostgreSqlEventSourcingScenario(options, store, checkpoints);
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        await Checkpoints.DisposeAsync();
        await Store.DisposeAsync();
    }
}
