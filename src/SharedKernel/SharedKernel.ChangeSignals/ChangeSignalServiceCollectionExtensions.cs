using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace SharedKernel.ChangeSignals;

/// <summary>Registers <see cref="IChangeSignals"/>.</summary>
public static class ChangeSignalServiceCollectionExtensions
{
    /// <summary>Registers change signals that are published in this process only, for tests and single-process hosts.</summary>
    /// <remarks>Resolve <see cref="ChangeSignalHub"/> to publish. A host with several processes registers a provider package instead.</remarks>
    /// <param name="services">The service collection.</param>
    /// <param name="channels">The channels the host serves, compared ordinally; at least one.</param>
    /// <param name="subscriberQueueCapacity">How many signals wait for the handler of one subscriber before they become one catch-up.</param>
    /// <param name="signalHistoryCapacity">How many of the newest signals the hub remembers for <see cref="IChangeSignals.ChangedSince"/>.</param>
    /// <returns>The same service collection.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="services"/> or <paramref name="channels"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="channels"/> is empty or holds a blank channel.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="subscriberQueueCapacity"/> or <paramref name="signalHistoryCapacity"/> is less than one.</exception>
    /// <exception cref="InvalidOperationException">Change signals are already registered.</exception>
    public static IServiceCollection AddInMemoryChangeSignals(
        this IServiceCollection services,
        IEnumerable<string> channels,
        int subscriberQueueCapacity = ChangeSignalHub.DefaultSubscriberQueueCapacity,
        int signalHistoryCapacity = ChangeSignalHub.DefaultSignalHistoryCapacity)
        => services.AddChangeSignalHub(channels, subscriberQueueCapacity, signalHistoryCapacity);

    /// <summary>Registers one <see cref="ChangeSignalHub"/> as itself and as <see cref="IChangeSignals"/>, for a provider package that feeds it.</summary>
    /// <remarks>
    /// The hub logs to the <see cref="ILogger{TCategoryName}"/> of the host, or nowhere when the host registered no logging. The
    /// service provider disposes it.
    /// </remarks>
    /// <param name="services">The service collection.</param>
    /// <param name="channels">The channels the host serves, compared ordinally; at least one.</param>
    /// <param name="subscriberQueueCapacity">How many signals wait for the handler of one subscriber before they become one catch-up.</param>
    /// <param name="signalHistoryCapacity">How many of the newest signals the hub remembers for <see cref="IChangeSignals.ChangedSince"/>.</param>
    /// <returns>The same service collection.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="services"/> or <paramref name="channels"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="channels"/> is empty or holds a blank channel.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="subscriberQueueCapacity"/> or <paramref name="signalHistoryCapacity"/> is less than one.</exception>
    /// <exception cref="InvalidOperationException">Change signals are already registered.</exception>
    public static IServiceCollection AddChangeSignalHub(
        this IServiceCollection services,
        IEnumerable<string> channels,
        int subscriberQueueCapacity = ChangeSignalHub.DefaultSubscriberQueueCapacity,
        int signalHistoryCapacity = ChangeSignalHub.DefaultSignalHistoryCapacity)
    {
        ArgumentNullException.ThrowIfNull(services);

        if (services.Any(static descriptor => descriptor.ServiceType == typeof(IChangeSignals)))
        {
            throw new InvalidOperationException("Change signals are already registered.");
        }

        var configured = ChangeSignalHub.Checked(channels, subscriberQueueCapacity, signalHistoryCapacity);

        services.AddSingleton(provider => new ChangeSignalHub(
            configured,
            provider.GetService<ILogger<ChangeSignalHub>>() ?? NullLogger<ChangeSignalHub>.Instance,
            subscriberQueueCapacity,
            signalHistoryCapacity));
        services.AddSingleton<IChangeSignals>(static provider => provider.GetRequiredService<ChangeSignalHub>());
        return services;
    }
}
