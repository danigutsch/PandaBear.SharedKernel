using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace SharedKernel.AspNetCore;

/// <summary>Registers the startup check of <see cref="ClientAddressTrustOptions"/>.</summary>
public static class ClientAddressTrustServiceCollectionExtensions
{
    /// <summary>
    /// Checks <see cref="ClientAddressTrustOptions"/> when the host starts: outside Development, a host with a feature that depends on
    /// the client address fails with <see cref="OptionsValidationException"/> unless a trusted reverse proxy is configured or
    /// <see cref="ClientAddressTrustOptions.DirectClientConnections"/> is set. A host with no such feature always passes.
    /// </summary>
    /// <remarks>
    /// The trusted forwarded-headers registrations and the SharedKernel rate-limiting registrations call this. Call it directly in a
    /// host that uses neither, and list the host's own dependent features in <see cref="ClientAddressTrustOptions.Consumers"/>.
    /// Calling it more than once is harmless.
    /// </remarks>
    /// <param name="services">The service collection.</param>
    /// <returns>The same service collection.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="services"/> is <see langword="null"/>.</exception>
    public static IServiceCollection AddClientAddressTrustValidation(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddOptions<ClientAddressTrustOptions>().ValidateOnStart();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<ClientAddressTrustOptions>, ClientAddressTrustValidator>());
        return services;
    }
}
