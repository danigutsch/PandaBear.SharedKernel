using System.Diagnostics.CodeAnalysis;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using SharedKernel.Idempotency;

namespace SharedKernel.Messaging.IntegrationEvents.EntityFrameworkCore;

/// <summary>
/// Registers integration event handlers behind the inbox idempotency decorator.
/// </summary>
public static class IdempotentIntegrationHandlerServiceCollectionExtensions
{
    /// <summary>
    /// Registers a handler as a scoped <see cref="IIntegrationEventHandler{TIntegrationEvent}"/> that runs once per event.
    /// </summary>
    /// <typeparam name="TIntegrationEvent">The integration event type.</typeparam>
    /// <typeparam name="THandler">The handler that the decorator wraps.</typeparam>
    /// <param name="services">The service collection to configure.</param>
    /// <param name="options">The inbox scope prefix and telemetry of the consumer.</param>
    /// <returns>The configured service collection.</returns>
    /// <remarks>
    /// The decorator needs an <see cref="IIdempotencyStore"/>, a <see cref="TimeProvider"/> and an
    /// <see cref="IIntegrationEventDuplicateRecorder"/>; <see cref="IntegrationEventRegistration{TContext}.WithPostgreSqlInboxDuplicates"/>
    /// registers the store and the recorder. Registering the same event twice keeps the first registration.
    /// </remarks>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="services"/> or <paramref name="options"/> is <see langword="null"/>.</exception>
    public static IServiceCollection AddIdempotentIntegrationHandler<TIntegrationEvent, [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] THandler>(
        this IServiceCollection services,
        IdempotentIntegrationEventOptions options)
        where TIntegrationEvent : IIntegrationEvent
        where THandler : class, IIntegrationEventHandler<TIntegrationEvent>
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(options);

        services.TryAddScoped<THandler>();
        services.TryAddScoped<IIntegrationEventHandler<TIntegrationEvent>>(provider => new IdempotentIntegrationHandler<TIntegrationEvent>(
            provider.GetRequiredService<THandler>(),
            provider.GetRequiredService<IIdempotencyStore>(),
            provider.GetRequiredService<TimeProvider>(),
            provider.GetRequiredService<IIntegrationEventDuplicateRecorder>(),
            options));

        return services;
    }
}
