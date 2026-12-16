using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace SharedKernel.Branding.Projection;

/// <summary>Registers the applier that keeps the local Branding projection current and the recovery services.</summary>
public static class BrandingProjectionDependencyInjection
{
    /// <summary>
    /// Adds the Branding projection applier; the host supplies <see cref="IBrandingProjectionStore" /> and the consumer
    /// delivery registration.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <returns>The service collection.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public static IServiceCollection AddBrandingProjection(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddSingleton(TimeProvider.System);
        services.TryAddScoped<BrandingProjectionApplier>();

        return services;
    }

    /// <summary>
    /// Adds the recovery service behind the audited recovery action; the host supplies
    /// <see cref="IBrandingProjectionStore" />.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <returns>The service collection.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public static IServiceCollection AddBrandingProjectionRecovery(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddSingleton(TimeProvider.System);
        services.TryAddScoped<BrandingProjectionRecoveryService>();

        return services;
    }
}
