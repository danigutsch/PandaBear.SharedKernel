using Microsoft.Extensions.DependencyInjection;

namespace SharedKernel.Messaging.IntegrationEvents;

/// <summary>Registers payload limits around the integration event serializer.</summary>
public static class IntegrationEventPayloadLimitServiceCollectionExtensions
{
    /// <summary>
    /// Wraps the registered <see cref="IIntegrationEventSerializer"/> in a <see cref="LimitedIntegrationEventSerializer"/>. Register the
    /// serializer first, such as through the generated registration; the lifetime of the serializer is kept.
    /// </summary>
    /// <param name="services">The service collection to configure.</param>
    /// <param name="limits">The payload limits.</param>
    /// <returns>The configured service collection.</returns>
    /// <exception cref="ArgumentNullException">Thrown when an argument is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">Thrown when no serializer is registered, or its registration is keyed.</exception>
    public static IServiceCollection LimitIntegrationEventPayloads(this IServiceCollection services, IntegrationEventPayloadLimits limits)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(limits);

        var index = services.ToList().FindLastIndex(descriptor => descriptor.ServiceType == typeof(IIntegrationEventSerializer));
        if (index < 0 || services[index].IsKeyedService)
        {
            throw new InvalidOperationException("Register the integration event serializer before limiting its payloads.");
        }

        var original = services[index];
        services[index] = ServiceDescriptor.Describe(
            typeof(IIntegrationEventSerializer),
            provider => new LimitedIntegrationEventSerializer(Resolve(provider, original), limits),
            original.Lifetime);

        return services;
    }

    private static IIntegrationEventSerializer Resolve(IServiceProvider provider, ServiceDescriptor original) => original switch
    {
        { ImplementationInstance: IIntegrationEventSerializer instance } => instance,
        { ImplementationFactory: { } factory } => (IIntegrationEventSerializer)factory(provider),
        { ImplementationType: { } type } => (IIntegrationEventSerializer)ActivatorUtilities.CreateInstance(provider, type),
        _ => throw new InvalidOperationException("The integration event serializer registration has no implementation."),
    };
}
