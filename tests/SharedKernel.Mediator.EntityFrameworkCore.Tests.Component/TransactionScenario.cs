using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using SharedKernel.Results;

namespace SharedKernel.Mediator.EntityFrameworkCore.Tests.Component;

/// <summary>A TestDbContext on one provider, with the service provider of the hooks and the transaction behaviors built over them, disposed together.</summary>
internal sealed class TransactionScenario : IAsyncDisposable
{
    private readonly ServiceProvider provider;

    private TransactionScenario(TestDbContext dbContext, ServiceProvider provider)
    {
        DbContext = dbContext;
        this.provider = provider;
    }

    /// <summary>Gets the context the behaviors run their transaction on.</summary>
    public TestDbContext DbContext { get; }

    /// <summary>Starts with a usable in-memory context, which is not a relational provider.</summary>
    public static TransactionScenario InMemory() => new(new TestDbContext(InMemoryOptions()), new ServiceCollection().BuildServiceProvider());

    /// <summary>Starts with an in-memory context that is already disposed.</summary>
    public static async Task<TransactionScenario> DisposedInMemory()
    {
        var scenario = InMemory();
        await scenario.DbContext.DisposeAsync();
        return scenario;
    }

    /// <summary>Starts with a SQLite context whose connection is open, so a transaction can begin.</summary>
    /// <param name="ct">The cancellation token.</param>
    /// <param name="services">Registers the hooks the result transaction behavior resolves, if any.</param>
    public static async Task<TransactionScenario> Sqlite(CancellationToken ct, Action<IServiceCollection>? services = null)
    {
        var dbContext = new TestDbContext(new DbContextOptionsBuilder<TestDbContext>().UseSqlite("Data Source=:memory:").Options);
        await dbContext.Database.OpenConnectionAsync(ct);
        var collection = new ServiceCollection();
        services?.Invoke(collection);
        return new TransactionScenario(dbContext, collection.BuildServiceProvider());
    }

    /// <summary>Starts with a SQLite context and, for each outcome, a hook that fails and a hook that does not, both recording into <paramref name="outcomes"/>.</summary>
    /// <param name="outcomes">Receives the recorded outcomes in call order.</param>
    /// <param name="ct">The cancellation token.</param>
    public static async Task<TransactionScenario> SqliteWithFailingThenWorkingHooks(List<string> outcomes, CancellationToken ct) => await Sqlite(
        ct,
        services => services
            .AddSingleton<IAfterCommit<ResultTransactionCommand, Result>>(new RecordingOutcomeHook(outcomes, fails: true))
            .AddSingleton<IAfterCommit<ResultTransactionCommand, Result>>(new RecordingOutcomeHook(outcomes, fails: false))
            .AddSingleton<IAfterRollback<ResultTransactionCommand, Result>>(new RecordingOutcomeHook(outcomes, fails: true))
            .AddSingleton<IAfterRollback<ResultTransactionCommand, Result>>(new RecordingOutcomeHook(outcomes, fails: false)));

    /// <summary>Creates the command transaction behavior over the context.</summary>
    public TestCommandTransactionBehavior<TRequest, TResponse> CommandTransaction<TRequest, TResponse>()
        where TRequest : IRequest<TResponse> => new(DbContext);

    /// <summary>Creates the result transaction behavior over the context and the hooks.</summary>
    public ResultTransactionBehavior<TRequest, Result> ResultTransaction<TRequest>()
        where TRequest : ICommand<Result> => new(DbContext, provider.GetRequiredService<IServiceScopeFactory>(), NullLogger.Instance);

    /// <summary>Disposes the context and then the service provider.</summary>
    public async ValueTask DisposeAsync()
    {
        await DbContext.DisposeAsync();
        await provider.DisposeAsync();
    }

    private static DbContextOptions<TestDbContext> InMemoryOptions() => new DbContextOptionsBuilder<TestDbContext>()
        .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
        .Options;
}
