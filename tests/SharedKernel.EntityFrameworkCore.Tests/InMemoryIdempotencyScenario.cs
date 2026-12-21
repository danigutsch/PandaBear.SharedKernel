using SharedKernel.Idempotency;
using SharedKernel.Idempotency.EntityFrameworkCore;

namespace SharedKernel.EntityFrameworkCore.Tests;

/// <summary>
/// The EF Core idempotency store and retention store over one empty in-memory context, with one operation to act on.
/// </summary>
internal sealed class InMemoryIdempotencyScenario : IAsyncDisposable
{
    private readonly ConsumerIdempotencyDbContext dbContext;

    private InMemoryIdempotencyScenario(ConsumerIdempotencyDbContext dbContext)
    {
        this.dbContext = dbContext;
        Store = new EfIdempotencyStore<ConsumerIdempotencyDbContext>(dbContext);
        Retention = new EfIdempotencyRetentionStore<ConsumerIdempotencyDbContext>(dbContext);
    }

    /// <summary>Gets the idempotency store.</summary>
    public EfIdempotencyStore<ConsumerIdempotencyDbContext> Store { get; }

    /// <summary>Gets the retention store.</summary>
    public EfIdempotencyRetentionStore<ConsumerIdempotencyDbContext> Retention { get; }

    /// <summary>Gets the operation the test acts on, which has no entry yet.</summary>
    public IdempotencyOperation Operation { get; } = IdempotencyOperationTestFactory.Create();

    /// <summary>Creates the scenario with a store that holds no entry.</summary>
    public static InMemoryIdempotencyScenario Empty() => new(ConsumerIdempotencyTestServices.Create());

    /// <inheritdoc />
    public async ValueTask DisposeAsync() => await dbContext.DisposeAsync();
}
