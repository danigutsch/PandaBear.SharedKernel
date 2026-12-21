using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;

namespace SharedKernel.Domain.EntityFrameworkCore.Tests.Component;

/// <summary>
/// An in-memory OrderDbContext with domain-event dispatch through a supplied dispatcher, in its own scope, disposed together.
/// </summary>
internal sealed class OrderScenario : IAsyncDisposable
{
    private readonly ServiceProvider provider;
    private readonly AsyncServiceScope scope;

    private OrderScenario(IDomainEventDispatcher dispatcher, SaveChangesInterceptor? afterDispatch)
    {
        provider = OrderServices.BuildProvider(dispatcher, afterDispatch);
        scope = provider.CreateAsyncScope();
        Context = scope.ServiceProvider.GetRequiredService<OrderDbContext>();
    }

    /// <summary>Gets the scoped context whose saves dispatch the events of changed aggregates.</summary>
    public OrderDbContext Context { get; }

    /// <summary>Starts with the events dispatched through <paramref name="dispatcher"/>.</summary>
    /// <param name="dispatcher">The dispatcher the interceptor publishes to.</param>
    public static OrderScenario Dispatching(IDomainEventDispatcher dispatcher) => new(dispatcher, null);

    /// <summary>Starts with the events dispatched through <paramref name="dispatcher"/> and a first save that fails after dispatch.</summary>
    /// <param name="dispatcher">The dispatcher the interceptor publishes to.</param>
    public static OrderScenario DispatchingWithFirstSaveFailing(IDomainEventDispatcher dispatcher) => new(dispatcher, new FailOnceSaveInterceptor());

    /// <summary>Disposes the scope and then the service provider.</summary>
    public async ValueTask DisposeAsync()
    {
        await scope.DisposeAsync();
        await provider.DisposeAsync();
    }
}
