using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using SharedKernel.Idempotency;
using SharedKernel.Idempotency.EntityFrameworkCore;

namespace SharedKernel.EntityFrameworkCore.Tests;

/// <summary>
/// PostgreSQL-backed idempotency store host whose save interceptor holds two concurrent TryStart calls until both are saving.
/// </summary>
internal sealed class PostgreSqlIdempotencyStoreScenario : IAsyncDisposable
{
    private readonly PostgreSqlTestDatabaseLease database;
    private readonly NpgsqlDataSource dataSource;
    private readonly ConcurrentSaveBarrierInterceptor saveBarrier;
    private readonly ServiceProvider serviceProvider;

    private PostgreSqlIdempotencyStoreScenario(
        PostgreSqlTestDatabaseLease database,
        NpgsqlDataSource dataSource,
        ConcurrentSaveBarrierInterceptor saveBarrier,
        ServiceProvider serviceProvider)
    {
        this.database = database;
        this.dataSource = dataSource;
        this.saveBarrier = saveBarrier;
        this.serviceProvider = serviceProvider;
    }

    /// <summary>
    /// Creates an isolated PostgreSQL database with the idempotency store, its context and the save barrier, creates the schema and returns the scenario, cleaning up if creation fails.
    /// </summary>
    public static async ValueTask<PostgreSqlIdempotencyStoreScenario> Create(
        PostgreSqlFixture fixture,
        CancellationToken ct)
    {
        var database = await fixture.CreateIsolatedDatabase(ct);
        var dataSource = database.CreateDataSource(nameof(PostgreSqlIdempotencyStoreScenario));
        var saveBarrier = new ConcurrentSaveBarrierInterceptor();
        var services = new ServiceCollection();
        services.AddSingleton(saveBarrier);
        services.AddIdempotencyStore<IdempotencyDbContext>();
        services.AddDbContext<IdempotencyDbContext>((serviceProvider, options) =>
        {
            options.UseNpgsql(dataSource);
            options.AddInterceptors(serviceProvider.GetRequiredService<ConcurrentSaveBarrierInterceptor>());
        });
        ServiceProvider? serviceProvider = null;
        try
        {
            serviceProvider = services.BuildServiceProvider(new ServiceProviderOptions
            {
                ValidateOnBuild = true,
                ValidateScopes = true,
            });

            await using var scope = serviceProvider.CreateAsyncScope();
            var dbContext = scope.ServiceProvider.GetRequiredService<IdempotencyDbContext>();
            await dbContext.Database.EnsureCreatedAsync(ct);

            return new PostgreSqlIdempotencyStoreScenario(database, dataSource, saveBarrier, serviceProvider);
        }
        catch (Exception creationFailure)
        {
            await PostgreSqlScenarioCleanup.DisposeResources(creationFailure, serviceProvider, dataSource, database);
            throw;
        }
    }

    /// <summary>
    /// Starts the same operation from two scopes at once, releases both saves together and returns both results.
    /// </summary>
    public async ValueTask<IdempotencyStartResult[]> TryStartConcurrently(CancellationToken ct)
    {
        var operation = new IdempotencyOperation(
            IdempotencyScope.From("catalog.integration-event.admin.tour.created.v1"),
            IdempotencyKey.From(Guid.CreateVersion7().ToString("N")));
        var startedAt = new DateTimeOffset(2026, 7, 20, 12, 0, 0, TimeSpan.Zero);
        await using var firstScope = serviceProvider.CreateAsyncScope();
        await using var secondScope = serviceProvider.CreateAsyncScope();
        var firstStore = firstScope.ServiceProvider.GetRequiredService<IIdempotencyStore>();
        var secondStore = secondScope.ServiceProvider.GetRequiredService<IIdempotencyStore>();

        var firstStart = firstStore.TryStart(operation, startedAt, TimeSpan.FromMinutes(5), ct).AsTask();
        var secondStart = secondStore.TryStart(operation, startedAt, TimeSpan.FromMinutes(5), ct).AsTask();
        await saveBarrier.BothSaving.WaitAsync(ct);
        saveBarrier.Release();

        return await Task.WhenAll(firstStart, secondStart);
    }

    /// <summary>
    /// Starts a new entry in the scope with the owner and start time and returns its operation. Opens the save barrier for good, so it suits scenarios that do not force concurrent saves.
    /// </summary>
    public async ValueTask<IdempotencyOperation> Seed(string scopeValue, string? retentionOwner, DateTimeOffset startedAt, CancellationToken ct)
    {
        saveBarrier.Release();
        var operation = new IdempotencyOperation(
            IdempotencyScope.From(scopeValue),
            IdempotencyKey.From(Guid.CreateVersion7().ToString("N")));
        await using var scope = serviceProvider.CreateAsyncScope();
        var store = scope.ServiceProvider.GetRequiredService<IIdempotencyStore>();
        var attempt = await store.TryStart(operation, startedAt, TimeSpan.FromMinutes(5), retentionOwner, ct);
        if (!attempt.Started)
        {
            throw new InvalidOperationException("The seeded operation could not be started.");
        }

        return operation;
    }

    /// <summary>
    /// Completes the operation at the given time.
    /// </summary>
    public async ValueTask Complete(IdempotencyOperation operation, DateTimeOffset completedAt, CancellationToken ct)
    {
        saveBarrier.Release();
        await using var scope = serviceProvider.CreateAsyncScope();
        var store = scope.ServiceProvider.GetRequiredService<IIdempotencyStore>();
        await store.Complete(operation, completedAt, resultFingerprint: null, ct);
    }

    /// <summary>
    /// Reads the stored entry of the operation, or null when it was deleted.
    /// </summary>
    public async ValueTask<IdempotencyEntry?> Find(IdempotencyOperation operation, CancellationToken ct)
    {
        await using var scope = serviceProvider.CreateAsyncScope();
        var store = scope.ServiceProvider.GetRequiredService<IIdempotencyStore>();
        return await store.Get(operation, ct);
    }

    /// <summary>
    /// Runs one retention purge batch through the registered retention store.
    /// </summary>
    public async ValueTask<IdempotencyRetentionPurgeResult> Purge(
        DateTimeOffset cutoff,
        string? ownerTrackedScopePrefix,
        string[] heldRetentionOwners,
        int batchSize,
        CancellationToken ct,
        string? scopePrefix = null)
    {
        await using var scope = serviceProvider.CreateAsyncScope();
        var retention = scope.ServiceProvider.GetRequiredService<IIdempotencyRetentionStore>();
        return await retention.PurgeExpired(cutoff, ownerTrackedScopePrefix, heldRetentionOwners, batchSize, ct, scopePrefix);
    }

    /// <summary>
    /// Runs one retention purge batch through the registered retention store, with a guard over the selected batch.
    /// </summary>
    public async ValueTask<IdempotencyRetentionPurgeResult> Purge(
        DateTimeOffset cutoff,
        string? ownerTrackedScopePrefix,
        string[] heldRetentionOwners,
        int batchSize,
        Func<IReadOnlyCollection<string>, CancellationToken, ValueTask<IReadOnlySet<string>>> guard,
        CancellationToken ct,
        string? scopePrefix = null)
    {
        await using var scope = serviceProvider.CreateAsyncScope();
        var retention = scope.ServiceProvider.GetRequiredService<IIdempotencyRetentionStore>();
        return await retention.PurgeExpired(cutoff, ownerTrackedScopePrefix, heldRetentionOwners, batchSize, guard, ct, scopePrefix);
    }

    /// <summary>Runs an inclusive retention purge through the registered retention store.</summary>
    public async ValueTask<IdempotencyRetentionPurgeResult> PurgeThrough(
        DateTimeOffset cutoff,
        string? ownerTrackedScopePrefix,
        string[] heldRetentionOwners,
        int batchSize,
        CancellationToken ct,
        string? scopePrefix = null,
        Func<IReadOnlyCollection<string>, CancellationToken, ValueTask<IReadOnlySet<string>>>? guard = null)
    {
        await using var scope = serviceProvider.CreateAsyncScope();
        var retention = scope.ServiceProvider.GetRequiredService<IIdempotencyRetentionStore>();
        return await retention.PurgeExpiredThrough(cutoff, ownerTrackedScopePrefix, heldRetentionOwners, batchSize, ct, scopePrefix, guard);
    }

    /// <summary>
    /// Runs a reporting purge in a new scope, which gets the retention store and the idempotency store of that scope's
    /// context, in the transaction that <paramref name="transaction" /> chooses.
    /// </summary>
    public async ValueTask<IdempotencyRetentionPurgeResult> PurgeReporting(
        Func<IIdempotencyRetentionStore, IIdempotencyStore, ValueTask<IdempotencyRetentionPurgeResult>> purge,
        PurgeTransaction transaction,
        CancellationToken ct)
    {
        saveBarrier.Release();
        await using var scope = serviceProvider.CreateAsyncScope();
        var retention = scope.ServiceProvider.GetRequiredService<IIdempotencyRetentionStore>();
        var store = scope.ServiceProvider.GetRequiredService<IIdempotencyStore>();
        if (transaction is PurgeTransaction.OwnedByStore)
        {
            return await purge(retention, store);
        }

        var dbContext = scope.ServiceProvider.GetRequiredService<IdempotencyDbContext>();
        await using var callerTransaction = await dbContext.Database.BeginTransactionAsync(ct);
        var result = await purge(retention, store);
        if (transaction is PurgeTransaction.CallerCommits)
        {
            await callerTransaction.CommitAsync(ct);
        }
        else
        {
            await callerTransaction.RollbackAsync(ct);
        }

        return result;
    }

    /// <summary>
    /// Locks the stored row of the operation with SELECT ... FOR UPDATE on a separate connection until the returned handle is disposed.
    /// </summary>
    public async ValueTask<IAsyncDisposable> LockEntry(IdempotencyOperation operation, CancellationToken ct)
    {
        var connection = await dataSource.OpenConnectionAsync(ct);
        try
        {
            var transaction = await connection.BeginTransactionAsync(ct);
            await using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = "SELECT 1 FROM messaging.idempotency_keys WHERE \"Key\" = @key FOR UPDATE";
            command.Parameters.AddWithValue("key", operation.Key.Value);
            _ = await command.ExecuteScalarAsync(ct) ?? throw new InvalidOperationException("The idempotency entry to lock was not found.");

            return new EntryLock(connection, transaction);
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }
    }

    /// <summary>
    /// Counts the stored idempotency entries.
    /// </summary>
    public async ValueTask<int> CountEntries(CancellationToken ct)
    {
        await using var scope = serviceProvider.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<IdempotencyDbContext>();
        return await dbContext.Set<IdempotencyEntryEntity>().CountAsync(ct);
    }

    /// <summary>
    /// Releases the provider, data source and isolated database.
    /// </summary>
    public async ValueTask DisposeAsync()
    {
        await PostgreSqlScenarioCleanup.DisposeResources(null, serviceProvider, dataSource, database);
    }

    private sealed class EntryLock(NpgsqlConnection connection, NpgsqlTransaction transaction) : IAsyncDisposable
    {
        public async ValueTask DisposeAsync()
        {
            await transaction.RollbackAsync();
            await connection.DisposeAsync();
        }
    }

    private sealed class IdempotencyDbContext(
        DbContextOptions<IdempotencyDbContext> options,
        IEnumerable<IDbContextConfiguration<IdempotencyDbContext>> configurations) : DbContext(options)
    {
        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);
            foreach (var configuration in configurations)
            {
                configuration.ConfigureModel(modelBuilder);
            }
        }
    }
}
