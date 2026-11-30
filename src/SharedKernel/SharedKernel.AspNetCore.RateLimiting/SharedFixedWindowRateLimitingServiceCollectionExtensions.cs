using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace SharedKernel.AspNetCore.RateLimiting;

/// <summary>Registers what the shared fixed-window policies need besides their store.</summary>
public static class SharedFixedWindowRateLimitingServiceCollectionExtensions
{
    /// <summary>
    /// Registers the telemetry of the shared fixed-window policies that
    /// <c>AddSharedRemoteIpFixedWindowPolicy</c> adds: the counter of decisions taken on the
    /// process-local allowance and the log events of a store outage or a missing store.
    /// </summary>
    /// <remarks>
    /// A store registration, such as <c>AddRedisSharedFixedWindowStore</c> from <c>PandaBear.SharedKernel.AspNetCore.RateLimiting.Redis</c>,
    /// calls it. A host that brings its own <see cref="ISharedFixedWindowStore"/> registers the store and calls this method. Calling it
    /// more than once registers the telemetry once. It also registers the startup check of
    /// <see cref="ClientAddressTrustOptions"/>, which the remote-address policies are subject to.
    /// </remarks>
    /// <param name="services">The service collection to configure.</param>
    /// <returns>The same service collection.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="services"/> is <see langword="null"/>.</exception>
    public static IServiceCollection AddSharedFixedWindowRateLimiting(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddMetrics();
        services.AddClientAddressTrustValidation();
        services.TryAddSingleton<SharedFixedWindowTelemetry>();
        return services;
    }
}
