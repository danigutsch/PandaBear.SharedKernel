using System.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Npgsql;
using SharedKernel.Npgsql;
using SharedKernel.Mediator.Transactions;
using SharedKernel.Results;

namespace SharedKernel.Mediator.EntityFrameworkCore;

/// <summary>
/// Runs a command that returns a <see cref="Result"/> or <see cref="Result{T}"/> in one retry-compatible EF Core transaction and commits
/// only when the result is successful.
/// </summary>
/// <remarks>
/// <para>
/// The package assembly is not a mediator module, so the generator does not discover this class. A consumer derives a sealed class in its own
/// module assembly, declares <c>[PipelineOrder(PipelineStage.Transaction)]</c> on it and registers a <see cref="DbContext"/> service.
/// </para>
/// <para>
/// Each attempt, inside <c>CreateExecutionStrategy().ExecuteAsync</c>, clears the change tracker, begins a read committed transaction, takes
/// the locks the request declares through <see cref="ITransactionLockDeclaration"/> at tier 0 with one new
/// <c>PostgreSqlOrderedTransactionLocks</c>, runs the handler, then commits on success and rolls back otherwise (an invalid default result
/// is not successful). Exceptions roll back and propagate so the strategy can retry transient failures.
/// </para>
/// <para>
/// When a transaction is already active the behavior joins it and takes no locks; it throws when that transaction runs at repeatable read,
/// serializable or snapshot isolation, because per-statement snapshots are required for checks that read state after taking locks.
/// <see cref="IAfterRollback{TRequest, TResponse}"/> and <see cref="IAfterCommit{TRequest, TResponse}"/> hooks run once after the last attempt.
/// Once the handler rejected the command or the transaction committed, the caller's cancellation token no longer applies: the rollback and the
/// hooks finish, and hooks that fail or cannot be resolved are logged without changing the response.
/// </para>
/// </remarks>
/// <typeparam name="TRequest">The command type.</typeparam>
/// <typeparam name="TResponse">The result type.</typeparam>
public class ResultTransactionBehavior<TRequest, TResponse> : IPipelineBehavior<TRequest, TResponse>
    where TRequest : ICommand<TResponse>
    where TResponse : struct, IResultLike<TResponse>
{
    private readonly DbContext dbContext;
    private readonly OutcomeHooks<TRequest, TResponse> hooks;

    /// <summary>
    /// Initializes the behavior.
    /// </summary>
    /// <param name="dbContext">The context that owns the transaction boundary.</param>
    /// <param name="scopeFactory">Creates the fresh scope the outcome hooks run in.</param>
    /// <param name="logger">Logs hook failures.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="dbContext"/>, <paramref name="scopeFactory"/>, or <paramref name="logger"/> is <see langword="null"/>.</exception>
    public ResultTransactionBehavior(DbContext dbContext, IServiceScopeFactory scopeFactory, ILogger logger)
    {
        ArgumentNullException.ThrowIfNull(dbContext);
        ArgumentNullException.ThrowIfNull(scopeFactory);
        ArgumentNullException.ThrowIfNull(logger);

        this.dbContext = dbContext;
        hooks = new OutcomeHooks<TRequest, TResponse>(scopeFactory, logger);
    }

    /// <inheritdoc />
    public async ValueTask<TResponse> Handle(TRequest request, RequestHandlerContinuation<TResponse> next, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(next);

        if (!dbContext.Database.IsRelational())
        {
            return await next().ConfigureAwait(false);
        }

        if (dbContext.Database.CurrentTransaction is { } active)
        {
            EnsureReadCommitted(active);
            return await next().ConfigureAwait(false);
        }

        var strategy = dbContext.Database.CreateExecutionStrategy();
        var (response, committed) = await strategy
            .ExecuteAsync((Behavior: this, Request: request, Next: next), RunAttempt, ct)
            .ConfigureAwait(false);

        await hooks.Run(request, response, committed).ConfigureAwait(false);
        return response;
    }

    private static void EnsureReadCommitted(IDbContextTransaction active)
    {
        var isolation = active.GetDbTransaction().IsolationLevel;
        if (isolation is IsolationLevel.RepeatableRead or IsolationLevel.Serializable or IsolationLevel.Snapshot)
        {
            throw new InvalidOperationException(
                $"The active transaction runs at {isolation} isolation. Command transactions require read committed so each statement sees fresh data.");
        }
    }

    private static async Task<(TResponse Response, bool Committed)> RunAttempt(
        (ResultTransactionBehavior<TRequest, TResponse> Behavior, TRequest Request, RequestHandlerContinuation<TResponse> Next) state,
        CancellationToken ct)
    {
        var dbContext = state.Behavior.dbContext;
        dbContext.ChangeTracker.Clear();
        try
        {
            var transaction = await dbContext.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct).ConfigureAwait(false);
            await using var _ = transaction.ConfigureAwait(false);

            await AcquireDeclaredLocks(dbContext, transaction, state.Request, ct).ConfigureAwait(false);

            var response = await state.Next().ConfigureAwait(false);
            if (response.IsSuccess)
            {
                await transaction.CommitAsync(ct).ConfigureAwait(false);
                return (response, true);
            }

            // WHY: The command is already rejected: a caller that gives up now must not turn that into an exception that skips the hooks.
            await transaction.RollbackAsync(CancellationToken.None).ConfigureAwait(false);
            dbContext.ChangeTracker.Clear();
            return (response, false);
        }
        catch
        {
            dbContext.ChangeTracker.Clear();
            throw;
        }
    }

    private static async ValueTask AcquireDeclaredLocks(
        DbContext dbContext,
        IDbContextTransaction transaction,
        TRequest request,
        CancellationToken ct)
    {
        if (request is not ITransactionLockDeclaration declaration)
        {
            return;
        }

        if (dbContext.Database.GetDbConnection() is not NpgsqlConnection connection
            || transaction.GetDbTransaction() is not NpgsqlTransaction npgsqlTransaction)
        {
            throw new InvalidOperationException("Declared transaction locks require the Npgsql provider.");
        }

        var locks = new PostgreSqlOrderedTransactionLocks(connection, npgsqlTransaction);
        await locks.Acquire(declaration.TransactionLocks.Select(static name => new PostgreSqlTransactionLockRequest(0, name)), ct).ConfigureAwait(false);
    }
}
