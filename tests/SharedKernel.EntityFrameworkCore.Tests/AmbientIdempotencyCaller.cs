using System.Transactions;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using SharedKernel.Idempotency;
using SharedKernel.Idempotency.EntityFrameworkCore;

namespace SharedKernel.EntityFrameworkCore.Tests;

/// <summary>One request with its own context and idempotency store inside an open transaction that the request owns.</summary>
internal sealed class AmbientIdempotencyCaller : IAsyncDisposable
{
    private static readonly TransactionOptions ReadCommitted = new() { IsolationLevel = System.Transactions.IsolationLevel.ReadCommitted };

    private readonly AmbientIdempotencyDbContext dbContext;
    private readonly CommittableTransaction? enlisted;

    private AmbientIdempotencyCaller(AmbientIdempotencyDbContext dbContext, CommittableTransaction? enlisted)
    {
        this.dbContext = dbContext;
        this.enlisted = enlisted;
        Store = new EfIdempotencyStore<AmbientIdempotencyDbContext>(dbContext);
    }

    /// <summary>Gets the store that works on the context of this caller.</summary>
    public EfIdempotencyStore<AmbientIdempotencyDbContext> Store { get; }

    /// <summary>Opens a caller and its transaction. Only a transaction begun on the context takes the isolation level.</summary>
    public static async ValueTask<AmbientIdempotencyCaller> Open(
        NpgsqlDataSource dataSource,
        AmbientTransactionKind kind,
        CancellationToken ct,
        System.Data.IsolationLevel isolationLevel = System.Data.IsolationLevel.ReadCommitted)
    {
        var dbContext = AmbientIdempotencyDbContext.Create(dataSource);
        dbContext.Database.AutoSavepointsEnabled = kind is not AmbientTransactionKind.ContextWithoutSavepoints;
        if (kind is not AmbientTransactionKind.Enlisted)
        {
            await dbContext.Database.BeginTransactionAsync(isolationLevel, ct);
            return new AmbientIdempotencyCaller(dbContext, enlisted: null);
        }

        var transaction = new CommittableTransaction(ReadCommitted);
        await dbContext.Database.OpenConnectionAsync(ct);
        dbContext.Database.EnlistTransaction(transaction);
        return new AmbientIdempotencyCaller(dbContext, transaction);
    }

    /// <summary>Starts the operation and then saves a business record inside one <see cref="TransactionScope"/>.</summary>
    public static async Task<IdempotencyStartResult> StartInTransactionScope(
        NpgsqlDataSource dataSource,
        IdempotencyOperation operation,
        DateTimeOffset startedAt,
        TimeSpan lockDuration,
        Guid recordId,
        CancellationToken ct)
    {
        using var scope = new TransactionScope(TransactionScopeOption.RequiresNew, ReadCommitted, TransactionScopeAsyncFlowOption.Enabled);
        await using var dbContext = AmbientIdempotencyDbContext.Create(dataSource);
        var store = new EfIdempotencyStore<AmbientIdempotencyDbContext>(dbContext);
        var result = await store.TryStart(operation, startedAt, lockDuration, ct);
        dbContext.Add(new FirstMessagingBusinessRecord(recordId));
        await dbContext.SaveChangesAsync(ct);
        scope.Complete();
        return result;
    }

    /// <summary>Gets the PostgreSQL process that runs the statements of this caller.</summary>
    public int ProcessId => ((NpgsqlConnection)dbContext.Database.GetDbConnection()).ProcessID;

    /// <summary>Stages a business record without saving it.</summary>
    public void StageRecord(Guid id) => dbContext.Add(new FirstMessagingBusinessRecord(id));

    /// <summary>Stages the removal of a business record that is not stored, which fails the next save with a concurrency conflict.</summary>
    public void StageRemovalOfMissingRecord(Guid id) => dbContext.Remove(new FirstMessagingBusinessRecord(id));

    /// <summary>Deletes every idempotency entry in the open transaction, as a retention purge does.</summary>
    public async Task DeleteEntries(CancellationToken ct) => await dbContext.Set<IdempotencyEntryEntity>().ExecuteDeleteAsync(ct);

    /// <summary>Saves the staged work and commits the transaction.</summary>
    public async ValueTask Commit(CancellationToken ct)
    {
        await dbContext.SaveChangesAsync(ct);
        if (enlisted is null)
        {
            await dbContext.Database.CommitTransactionAsync(ct);
        }
        else
        {
            enlisted.Commit();
        }
    }

    /// <summary>Rolls the transaction back.</summary>
    public async ValueTask Rollback(CancellationToken ct)
    {
        if (enlisted is null)
        {
            await dbContext.Database.RollbackTransactionAsync(ct);
        }
        else
        {
            enlisted.Rollback();
        }
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        await dbContext.DisposeAsync();
        enlisted?.Dispose();
    }
}
