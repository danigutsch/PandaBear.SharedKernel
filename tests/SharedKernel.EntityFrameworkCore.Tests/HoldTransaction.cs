using Microsoft.Extensions.DependencyInjection;
using System.Data;
using Microsoft.EntityFrameworkCore;
using SharedKernel.DispositionHold;
using SharedKernel.EntityFrameworkCore.Npgsql;

namespace SharedKernel.EntityFrameworkCore.Tests;

/// <summary>
/// One scope of the hold store, guard and context, optionally inside an open transaction, standing for one caller.
/// </summary>
internal sealed class HoldTransaction : IAsyncDisposable
{
    private readonly AsyncServiceScope scope;
    private readonly DispositionHoldTestDbContext dbContext;

    private HoldTransaction(AsyncServiceScope scope)
    {
        this.scope = scope;
        dbContext = scope.ServiceProvider.GetRequiredService<DispositionHoldTestDbContext>();
        Store = scope.ServiceProvider.GetRequiredService<IDispositionHoldStore>();
        Guard = scope.ServiceProvider.GetRequiredService<IDispositionHoldGuard>();
    }

    /// <summary>Gets the hold store of this caller.</summary>
    public IDispositionHoldStore Store { get; }

    /// <summary>Gets the hold guard of this caller.</summary>
    public IDispositionHoldGuard Guard { get; }

    /// <summary>Opens a caller, beginning a transaction when asked.</summary>
    public static async ValueTask<HoldTransaction> Open(
        IServiceProvider services,
        bool beginTransaction,
        IsolationLevel isolationLevel,
        CancellationToken ct)
    {
        var holdTransaction = new HoldTransaction(services.CreateAsyncScope());
        if (beginTransaction)
        {
            await holdTransaction.dbContext.Database.BeginTransactionAsync(isolationLevel, ct);
        }

        return holdTransaction;
    }

    /// <summary>Reads any row inside the open transaction, so the transaction has already run a statement.</summary>
    public async ValueTask RunAnyQuery(CancellationToken ct) =>
        _ = await dbContext.Database.SqlQuery<int>($"SELECT 1 AS \"Value\"").ToListAsync(ct);

    /// <summary>Reads restraining IDs for an advisory query against the caller's document scope.</summary>
    public async Task<List<Guid>> ReadRestrainingHoldIds(DispositionScope scope, DateTimeOffset at, CancellationToken ct) =>
        await dbContext.Set<Hold>().AsNoTracking()
            .Where(hold => hold.Scope == scope)
            .WhereRestrainingAt(at)
            .Select(hold => hold.Id)
            .OrderBy(id => id)
            .ToListAsync(ct);

    /// <summary>Creates a savepoint in the open transaction.</summary>
    public async ValueTask CreateSavepoint(string name, CancellationToken ct) =>
        await dbContext.Database.CurrentTransaction!.CreateSavepointAsync(name, ct);

    /// <summary>Rolls the open transaction back to a savepoint, releasing locks taken after it.</summary>
    public async ValueTask RollbackToSavepoint(string name, CancellationToken ct) =>
        await dbContext.Database.CurrentTransaction!.RollbackToSavepointAsync(name, ct);

    /// <summary>Saves staged changes as a host does, so a violated rule is reported by name.</summary>
    public async Task SaveTranslatingConflicts(CancellationToken ct) =>
        await dbContext.SaveChangesTranslatingConflicts(new NpgsqlConstraintViolationParser(), ct);

    /// <summary>Saves staged changes and commits the open transaction.</summary>
    public async ValueTask Commit(CancellationToken ct)
    {
        await dbContext.SaveChangesAsync(ct);
        await dbContext.Database.CommitTransactionAsync(ct);
    }

    /// <summary>Checks the scopes in a fresh transaction each round, rolling back between rounds, to provoke lock crossings.</summary>
    public async Task CheckRepeatedly(
        IReadOnlyCollection<DispositionScope> scopes,
        DateTimeOffset at,
        int rounds,
        CancellationToken ct)
    {
        await Task.Yield();
        for (var round = 0; round < rounds; round++)
        {
            _ = await Guard.Check(scopes, at, ct);
            await dbContext.Database.RollbackTransactionAsync(ct);
            await dbContext.Database.BeginTransactionAsync(ct);
        }
    }

    /// <summary>Rolls the open transaction back and begins a new one, as a retry attempt does.</summary>
    public async ValueTask Restart(CancellationToken ct)
    {
        await dbContext.Database.RollbackTransactionAsync(ct);
        await dbContext.Database.BeginTransactionAsync(ct);
    }

    /// <summary>Rolls the open transaction back.</summary>
    public async ValueTask Rollback(CancellationToken ct) => await dbContext.Database.RollbackTransactionAsync(ct);

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        await dbContext.DisposeAsync();
        await scope.DisposeAsync();
    }
}
