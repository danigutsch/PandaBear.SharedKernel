using System.Collections.Concurrent;
using System.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using SharedKernel.Idempotency;
using SharedKernel.Idempotency.EntityFrameworkCore;
using SharedKernel.Messaging.IntegrationEvents.EntityFrameworkCore;

namespace SharedKernel.EntityFrameworkCore.Tests;

/// <summary>Hosts independent inbox operations in a fixture-owned PostgreSQL database.</summary>
internal sealed class PostgreSqlInboxDuplicateScenario(
    PostgreSqlTestDatabaseLease database, NpgsqlDataSource dataSource, ServiceProvider provider,
    ConcurrentQueue<string> commands) : IAsyncDisposable
{
    private NpgsqlConnection? _pause;

    /// <summary>The executed PostgreSQL operations whose SQL and bounded projection can be inspected.</summary>
    public ConcurrentQueue<string> Commands => commands;

    /// <summary>Builds an inbox operation for an event handled by the selected scope.</summary>
    public static IdempotencyOperation Operation(string scope, Guid eventId) =>
        new(IdempotencyScope.From(scope), IdempotencyKey.From(eventId.ToString("N")));

    /// <summary>Creates a database using a custom inbox schema and parent table name.</summary>
    public static async Task<PostgreSqlInboxDuplicateScenario> Create(
        PostgreSqlFixture fixture, CancellationToken ct, bool enableObservations = true,
        string observationTable = "observations", string? overlappingPrefix = null)
    {
        var database = await fixture.CreateIsolatedDatabase(ct);
        NpgsqlDataSource? dataSource = null;
        ServiceProvider? provider = null;
        try
        {
            dataSource = database.CreateDataSource(nameof(PostgreSqlInboxDuplicateScenario));
            var services = new ServiceCollection();
            var registration = services.AddIntegrationEvents<ConsumerTransportDbContext>().WithInbox(ConfigureInbox);
            if (enableObservations)
            {
                registration
                    .WithPostgreSqlInboxDuplicates("gallery", "gallery.integration-event.", observationTable)
                    .WithPostgreSqlInboxDuplicates("media", "media.integration-event.", observationTable);
                if (overlappingPrefix is not null)
                {
                    registration.WithPostgreSqlInboxDuplicates("another-consumer", overlappingPrefix, observationTable);
                }
            }

            var commands = new ConcurrentQueue<string>();
            services.AddDbContext<ConsumerTransportDbContext>(options => options.UseNpgsql(dataSource)
                .EnableServiceProviderCaching(false)
                .LogTo(commands.Enqueue, [RelationalEventId.CommandExecuted]));
            provider = services.BuildServiceProvider();
            await using var scope = provider.CreateAsyncScope();
            var context = scope.ServiceProvider.GetRequiredService<ConsumerTransportDbContext>();
            await context.Database.EnsureCreatedAsync(ct);
            return new PostgreSqlInboxDuplicateScenario(database, dataSource, provider, commands);
        }
        catch (Exception failure)
        {
            await PostgreSqlScenarioCleanup.DisposeResources(failure, provider, dataSource, database);
            throw;
        }
    }

    /// <summary>Attempts to activate a consumer binding with the supplied configuration.</summary>
    public static void RegisterObservationTable(string consumerName, string scopePrefix, string tableName) =>
        new ServiceCollection().AddIntegrationEvents<ConsumerTransportDbContext>()
            .WithPostgreSqlInboxDuplicates(consumerName, scopePrefix, tableName);

    /// <summary>Attempts to record an observation using an unrelated EF Core provider.</summary>
    public static async Task RecordWithInMemoryProvider(CancellationToken ct)
    {
        var services = new ServiceCollection();
        services.AddIntegrationEvents<ConsumerTransportDbContext>().WithPostgreSqlInboxDuplicates("consumer", "inbox.");
        services.AddDbContext<ConsumerTransportDbContext>(options => options
            .UseInMemoryDatabase(nameof(PostgreSqlInboxDuplicateScenario)).EnableServiceProviderCaching(false));
        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var recorder = scope.ServiceProvider.GetRequiredService<IntegrationEventInboxDuplicateRecorder<ConsumerTransportDbContext>>();
        await recorder.Record(IdempotencyScope.From("inbox.event"), Guid.CreateVersion7(), DateTimeOffset.UnixEpoch, ct);
    }

    /// <summary>Attempts to start an inbox operation from an independent scope.</summary>
    public async Task<IdempotencyStartResult> TryStart(
        IdempotencyOperation operation, DateTimeOffset startedAt, CancellationToken ct)
    {
        await using var scope = provider.CreateAsyncScope();
        var store = scope.ServiceProvider.GetRequiredService<IIdempotencyStore>();
        return await store.TryStart(operation, startedAt, TimeSpan.FromMinutes(5), ct);
    }

    /// <summary>Starts and completes an inbox operation.</summary>
    public async Task Complete(
        IdempotencyOperation operation, DateTimeOffset completedAt, CancellationToken ct, string? owner = null)
    {
        await using var scope = provider.CreateAsyncScope();
        var store = scope.ServiceProvider.GetRequiredService<IIdempotencyStore>();
        await store.TryStart(operation, completedAt, TimeSpan.FromMinutes(5), owner, ct);
        await store.Complete(operation, completedAt, "private fingerprint", ct);
    }

    /// <summary>Starts and completes the inbox operation of a new event handled by the scope.</summary>
    /// <param name="scope">The inbox scope that handled the event.</param>
    /// <param name="completedAt">When the operation started and completed.</param>
    /// <param name="ct">Cancels the writes.</param>
    public async Task<CompletedInboxOperation> CompleteNew(string scope, DateTimeOffset completedAt, CancellationToken ct)
    {
        var eventId = Guid.CreateVersion7();
        var operation = Operation(scope, eventId);
        await Complete(operation, completedAt, ct);
        return new CompletedInboxOperation(eventId, operation);
    }

    /// <summary>Reads the parent independently of the observation store.</summary>
    public async Task<IdempotencyEntry?> ReadEntry(IdempotencyOperation operation, CancellationToken ct)
    {
        await using var scope = provider.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<IIdempotencyStore>().Get(operation, ct);
    }

    /// <summary>Reads the original PostgreSQL parent row version.</summary>
    public async Task<long> ReadEntryVersion(IdempotencyOperation operation, CancellationToken ct)
    {
        await using var scope = provider.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<ConsumerTransportDbContext>();
        return await context.Database.SqlQuery<long>($"""
            SELECT xmin::text::bigint AS "Value" FROM custom_inbox.operations
            WHERE "Scope" = {operation.Scope.Value} AND "Key" = {operation.Key.Value}
            """).SingleAsync(ct);
    }

    /// <summary>Records the completed observation in a separate scoped context.</summary>
    public async Task<bool> Record(
        IdempotencyScope inboxScope, Guid eventId, DateTimeOffset observedAt, CancellationToken ct)
    {
        await using var scope = provider.CreateAsyncScope();
        var recorder = scope.ServiceProvider.GetRequiredService<IntegrationEventInboxDuplicateRecorder<ConsumerTransportDbContext>>();
        return await recorder.Record(inboxScope, eventId, observedAt, ct);
    }

    /// <summary>Reads one bounded page of metadata.</summary>
    public async Task<IntegrationEventInboxDuplicatePage> ReadPage(
        string consumer, CancellationToken ct, Guid? eventId = null, int limit = 20,
        IntegrationEventInboxDuplicateCursor? cursor = null)
    {
        await using var scope = provider.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<ConsumerTransportDbContext>();
        return await IntegrationEventInboxDuplicates.ReadPage(context, consumer, eventId, limit, cursor, ct);
    }

    /// <summary>Reads one bounded page of metadata using the requested observation cutoff.</summary>
    public async Task<IntegrationEventInboxDuplicatePage> ReadPage(
        string consumer, DateTimeOffset? observedSince, Guid? eventId, int limit,
        IntegrationEventInboxDuplicateCursor? cursor, CancellationToken ct)
    {
        await using var scope = provider.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<ConsumerTransportDbContext>();
        return await IntegrationEventInboxDuplicates.ReadPage(context, consumer, eventId, observedSince, limit, cursor, ct);
    }

    /// <summary>Reads the selected consumer's retained duplicate aggregate.</summary>
    public async Task<IntegrationEventInboxDuplicateHealth> ReadHealth(string consumer, CancellationToken ct)
    {
        await using var scope = provider.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<ConsumerTransportDbContext>();
        return await IntegrationEventInboxDuplicates.ReadHealth(context, consumer, ct);
    }

    /// <summary>Purges through the existing retained idempotency cleanup path.</summary>
    public async Task<IdempotencyRetentionPurgeResult> Purge(
        DateTimeOffset cutoff, string prefix, IReadOnlyCollection<string> heldOwners, CancellationToken ct)
    {
        await using var scope = provider.CreateAsyncScope();
        var retention = scope.ServiceProvider.GetRequiredService<IIdempotencyRetentionStore>();
        return await retention.PurgeExpired(cutoff, prefix, heldOwners, batchSize: 10, ct, prefix);
    }

    /// <summary>Moves the raw storage counter to its representable limit.</summary>
    public async Task Saturate(Guid eventId, CancellationToken ct)
    {
        await using var scope = provider.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<ConsumerTransportDbContext>();
        await context.Database.ExecuteSqlAsync($"""
            UPDATE custom_inbox.observations SET "DuplicateCount" = {int.MaxValue} WHERE "EventId" = {eventId}
            """, ct);
    }

    /// <summary>Records in a rollback-only transaction and leaves the scoped caller's state untouched.</summary>
    public async Task<bool> RecordAndRollback(
        IdempotencyScope inboxScope, Guid eventId, DateTimeOffset observedAt, CancellationToken ct)
    {
        await using var scope = provider.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<ConsumerTransportDbContext>();
        await using var transaction = await context.Database.BeginTransactionAsync(ct);
        var recorder = scope.ServiceProvider.GetRequiredService<IntegrationEventInboxDuplicateRecorder<ConsumerTransportDbContext>>();
        var recorded = await recorder.Record(inboxScope, eventId, observedAt, ct);
        await transaction.RollbackAsync(ct);
        return recorded;
    }

    /// <summary>
    /// Begins a transaction of a snapshot isolation level in a separate scoped context and reads the observations once,
    /// which takes the snapshot that every later statement of the transaction sees.
    /// </summary>
    /// <param name="isolation">REPEATABLE READ or SERIALIZABLE.</param>
    /// <param name="ct">Cancels the read.</param>
    public async Task<PostgreSqlInboxDuplicateSnapshot> BeginSnapshot(IsolationLevel isolation, CancellationToken ct)
    {
        var scope = provider.CreateAsyncScope();
        IDbContextTransaction? transaction = null;
        try
        {
            var context = scope.ServiceProvider.GetRequiredService<ConsumerTransportDbContext>();
            transaction = await context.Database.BeginTransactionAsync(isolation, ct);
            _ = await context.Database.SqlQuery<long>($"""
                SELECT count(*) AS "Value" FROM custom_inbox.observations
                """).SingleAsync(ct);
            return new PostgreSqlInboxDuplicateSnapshot(scope, transaction);
        }
        catch
        {
            if (transaction is not null)
            {
                await transaction.DisposeAsync();
            }

            await scope.DisposeAsync();
            throw;
        }
    }

    /// <summary>Cancels an observation after PostgreSQL has blocked its write on the retained parent row.</summary>
    public async Task<BlockedObservation> CancelBlockedObservation(
        IdempotencyOperation operation, Guid eventId, DateTimeOffset observedAt, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await using var hold = connection.CreateCommand();
        hold.Transaction = transaction;
        hold.CommandText = """
            SELECT 1 FROM custom_inbox.operations WHERE "Scope" = @scope AND "Key" = @key FOR UPDATE
            """;
        hold.Parameters.AddWithValue("scope", operation.Scope.Value);
        hold.Parameters.AddWithValue("key", operation.Key.Value);
        _ = await hold.ExecuteScalarAsync(ct) ?? throw new InvalidOperationException("The completed operation row to hold was not found.");

        using var cancelRecord = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var write = Record(operation.Scope, eventId, observedAt, cancelRecord.Token);
        var blocked = false;
        var canceled = false;
        try
        {
            blocked = await IsWriterBlocked(connection.ProcessID, ct);
        }
        finally
        {
            await cancelRecord.CancelAsync();
            try
            {
                await write;
            }
            catch (OperationCanceledException)
            {
                canceled = true;
            }
        }

        return new BlockedObservation(blocked, canceled);
    }

    /// <summary>
    /// Makes every observation write pause after its primary key entry and before its consumer event entry. PostgreSQL
    /// writes the index entries of a row in the order the indexes were created, so the pausing index is created before the
    /// consumer event index, which is created again from its own definition. The writes wait for a lock that this scenario holds
    /// until <see cref="ResumeWrites"/>.
    /// </summary>
    public async Task PauseBetweenUniqueIndexEntries(CancellationToken ct)
    {
        await using var scope = provider.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<ConsumerTransportDbContext>();
        await context.Database.ExecuteSqlAsync($"""
            CREATE FUNCTION custom_inbox.paused(value text) RETURNS text LANGUAGE plpgsql IMMUTABLE AS
            'BEGIN PERFORM pg_advisory_xact_lock_shared(1); RETURN value; END';
            DO '
            DECLARE consumer_event regclass; definition text;
            BEGIN
                SELECT indexrelid, pg_get_indexdef(indexrelid) INTO STRICT consumer_event, definition FROM pg_index
                WHERE indrelid = ''custom_inbox.observations''::regclass AND indisunique AND NOT indisprimary;
                EXECUTE ''DROP INDEX '' || consumer_event;
                CREATE INDEX paused_entry ON custom_inbox.observations (custom_inbox.paused("ConsumerName"));
                EXECUTE definition;
            END';
            """, ct);
        _pause = await dataSource.OpenConnectionAsync(ct);
        await using var command = _pause.CreateCommand();
        command.CommandText = "SELECT pg_advisory_lock(1)";
        await command.ExecuteNonQueryAsync(ct);
    }

    /// <summary>Lets the writes that pause between their unique index entries continue.</summary>
    public async Task ResumeWrites(CancellationToken ct)
    {
        if (_pause is null)
        {
            throw new InvalidOperationException("No pause was requested.");
        }

        await using var command = _pause.CreateCommand();
        command.CommandText = "SELECT pg_advisory_unlock(1)";
        await command.ExecuteNonQueryAsync(ct);
    }

    /// <summary>Waits until the given number of observation writes wait for the pause or for each other.</summary>
    public async Task<bool> AreWritesWaiting(int count, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT count(*) >= @count FROM pg_stat_activity WHERE datname = current_database() AND wait_event_type = 'Lock'
            """;
        command.Parameters.AddWithValue("count", count);
        return await BecomesTrue(command, ct);
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        if (_pause is not null)
        {
            await _pause.DisposeAsync();
        }

        await PostgreSqlScenarioCleanup.DisposeResources(null, provider, dataSource, database);
    }

    private static void ConfigureInbox(IdempotencyStorageOptions options)
    {
        options.Schema = "custom_inbox";
        options.TableName = "operations";
    }

    private async Task<bool> IsWriterBlocked(int blockingProcessId, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT EXISTS (
                SELECT 1 FROM pg_stat_activity
                WHERE datname = current_database() AND @blocker = ANY(pg_blocking_pids(pid))
            )
            """;
        command.Parameters.AddWithValue("blocker", blockingProcessId);
        return await BecomesTrue(command, ct);
    }

    private static async Task<bool> BecomesTrue(NpgsqlCommand command, CancellationToken ct)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(TimeSpan.FromSeconds(10));
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(20));
        try
        {
            while (await timer.WaitForNextTickAsync(limit.Token))
            {
                if (await command.ExecuteScalarAsync(limit.Token) is true)
                {
                    return true;
                }
            }
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            // The caller can still cancel and observe the concurrent write on timeout.
        }

        return false;
    }
}
