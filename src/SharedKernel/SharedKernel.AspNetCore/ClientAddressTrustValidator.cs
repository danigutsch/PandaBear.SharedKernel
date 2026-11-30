using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace SharedKernel.AspNetCore;

/// <summary>
/// Refuses, outside Development, a host that has a feature depending on the client address but neither trusts a reverse proxy nor says
/// that clients connect directly.
/// </summary>
/// <param name="services">The host services; the environment is optional, and a host without one counts as not Development.</param>
/// <param name="rateLimiter">The rate limiter options, whose remote-address policies count as dependent features.</param>
internal sealed class ClientAddressTrustValidator(IServiceProvider services, IOptions<RateLimiterOptions> rateLimiter)
    : IValidateOptions<ClientAddressTrustOptions>
{
    /// <inheritdoc />
    public ValidateOptionsResult Validate(string? name, ClientAddressTrustOptions options)
    {
        if (options.TrustedProxyConfigured
            || options.DirectClientConnections
            || services.GetService<IHostEnvironment>()?.IsDevelopment() == true)
        {
            return ValidateOptionsResult.Success;
        }

        string[] consumers = [.. options.Consumers.Concat(RemoteAddressPolicies.Of(rateLimiter.Value)).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];
        return consumers.Length == 0
            ? ValidateOptionsResult.Success
            : ValidateOptionsResult.Fail(
                $"These features depend on the client address: {string.Join(", ", consumers)}. No trusted reverse proxy is configured, "
                + "so a forwarded client address is ignored. Add the reverse proxies in front of this host to KnownProxies or "
                + "KnownNetworks in the forwarded-headers configuration section (Security:ForwardedHeaders by default), or set "
                + "DirectClientConnections to true in that section when clients connect to this host directly.");
    }
}
