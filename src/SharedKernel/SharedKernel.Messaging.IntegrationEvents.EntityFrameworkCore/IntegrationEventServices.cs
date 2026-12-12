using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using SharedKernel.EntityFrameworkCore;

namespace SharedKernel.Messaging.IntegrationEvents.EntityFrameworkCore;

/// <summary>
/// Adds the provider-neutral services behind <see cref="IntegrationEventRegistration{TContext}" />.
/// </summary>
/// <typeparam name="TContext">The context that owns the messaging components.</typeparam>
internal static class IntegrationEventServices<TContext>
    where TContext : DbContext
{
    private const string ChooseDefaultOutboxCall = "AddIntegrationEvents<TContext>().AsDefaultOutbox()";

    /// <summary>Adds the context's outbox writer, keyed by the context and as the default candidate.</summary>
    /// <param name="services">Collection that receives the registrations.</param>
    public static void AddOutbox(IServiceCollection services)
    {
        AddStorageOptions(services, configureStorage: null);
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddScoped(serviceProvider => new EfIntegrationEventOutbox<TContext>(
            serviceProvider.GetRequiredService<TContext>(),
            serviceProvider.GetRequiredService<TimeProvider>(),
            serviceProvider.GetKeyedService<IIntegrationEventSerializer>(typeof(TContext))
                ?? serviceProvider.GetRequiredService<IIntegrationEventSerializer>()));
        services.TryAddKeyedScoped<IIntegrationEventOutbox>(
            typeof(TContext),
            (serviceProvider, _) => serviceProvider.GetRequiredService<EfIntegrationEventOutbox<TContext>>());
        ContextKeyedDefault<IIntegrationEventOutbox>.Register(services, typeof(TContext), ChooseDefaultOutboxCall);
        services.TryAddScoped<IDomainEventIntegrationEventOutbox, EfDomainEventIntegrationEventOutbox>();
        AddOutboxMapping(services);
    }

    /// <summary>Makes the context's outbox the unkeyed default.</summary>
    /// <param name="services">Collection that receives the registrations.</param>
    public static void ChooseDefaultOutbox(IServiceCollection services) =>
        ContextKeyedDefault<IIntegrationEventOutbox>.Choose(services, typeof(TContext));

    /// <summary>Adds the context's relay, its options and its hosted service.</summary>
    /// <param name="services">Collection that receives the registrations.</param>
    /// <param name="configureOptions">Optional relay configuration.</param>
    public static void AddOutboxRelay(IServiceCollection services, Action<IntegrationEventOutboxRelayOptions>? configureOptions)
    {
        AddDeliveryOptions(services, IntegrationEventOptionsNames.Relay<TContext>(), configureOptions);
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<EfIntegrationEventOutboxRelay<TContext>>();
        services.AddHostedService<IntegrationEventOutboxRelayHostedService<TContext>>();
    }

    /// <summary>Adds named, validated delivery options for a relay or consumer.</summary>
    /// <param name="services">Collection that receives the registrations.</param>
    /// <param name="optionsName">The options name of the relay or consumer.</param>
    /// <param name="configureOptions">Optional delivery configuration.</param>
    public static void AddDeliveryOptions(
        IServiceCollection services, string optionsName, Action<IntegrationEventOutboxRelayOptions>? configureOptions)
    {
        var optionsBuilder = services.AddOptions<IntegrationEventOutboxRelayOptions>(optionsName).ValidateOnStart();
        if (configureOptions is not null)
        {
            optionsBuilder.Configure(configureOptions);
        }

        services.TryAddEnumerable(
            ServiceDescriptor.Singleton<
                IValidateOptions<IntegrationEventOutboxRelayOptions>,
                IntegrationEventOutboxRelayOptionsValidator>());
    }

    /// <summary>Adds the context's validated storage options.</summary>
    /// <param name="services">Collection that receives the registrations.</param>
    /// <param name="configureStorage">Optional storage configuration.</param>
    public static void AddStorageOptions(IServiceCollection services, Action<IntegrationEventStorageOptions>? configureStorage)
    {
        var optionsBuilder = services.AddOptions<IntegrationEventStorageOptions>(IntegrationEventOptionsNames.Storage<TContext>())
            .ValidateOnStart();
        if (configureStorage is not null)
        {
            optionsBuilder.Configure(configureStorage);
        }

        services.TryAddEnumerable(
            ServiceDescriptor.Singleton<
                IValidateOptions<IntegrationEventStorageOptions>,
                IntegrationEventStorageOptionsValidator>());
    }

    /// <summary>Maps the outbox table in the context.</summary>
    /// <param name="services">Collection that receives the registrations.</param>
    public static void AddOutboxMapping(IServiceCollection services) =>
        services.TryAddEnumerable(
            ServiceDescriptor.Singleton<IDbContextConfiguration<TContext>, IntegrationEventOutboxDbContextConfiguration<TContext>>());

    /// <summary>Maps the transport table in the context.</summary>
    /// <param name="services">Collection that receives the registrations.</param>
    public static void AddTransportMapping(IServiceCollection services) =>
        services.TryAddEnumerable(
            ServiceDescriptor.Singleton<IDbContextConfiguration<TContext>, IntegrationEventTransportDbContextConfiguration<TContext>>());
}
