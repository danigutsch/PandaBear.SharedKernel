using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace SharedKernel.Messaging.IntegrationEvents.EntityFrameworkCore;

/// <summary>
/// Starts the registration of EF Core integration-event persistence and delivery.
/// </summary>
public static class IntegrationEventServiceCollectionExtensions
{
    /// <summary>
    /// Begins integration-event composition for one owning context. Every outbox, inbox, storage mapping, relay,
    /// producer and consumer of the context is registered through the returned builder.
    /// </summary>
    /// <param name="services">The service collection to configure.</param>
    /// <typeparam name="TContext">The context that owns the selected messaging components.</typeparam>
    /// <returns>A context-qualified registration builder.</returns>
    /// <exception cref="ArgumentNullException">The service collection is null.</exception>
    public static IntegrationEventRegistration<TContext> AddIntegrationEvents<TContext>(this IServiceCollection services)
        where TContext : DbContext
    {
        ArgumentNullException.ThrowIfNull(services);

        return new IntegrationEventRegistration<TContext>(services);
    }
}
