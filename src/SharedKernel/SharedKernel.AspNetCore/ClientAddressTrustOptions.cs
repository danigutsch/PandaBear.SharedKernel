namespace SharedKernel.AspNetCore;

/// <summary>
/// Says where a host gets the client address from, so that features keyed on it (a remote-address rate-limit policy, for example)
/// do not start on an address the host cannot rely on. <see cref="ClientAddressTrustServiceCollectionExtensions.AddClientAddressTrustValidation"/>
/// checks it when the host starts.
/// </summary>
/// <remarks>
/// Outside Development a host with at least one feature that depends on the client address must set either
/// <see cref="TrustedProxyConfigured"/> or <see cref="DirectClientConnections"/>. Without a trusted reverse proxy the forwarded
/// address is ignored, so behind a reverse proxy every client would share the proxy's address; without that statement the host
/// cannot tell this from clients that really connect directly.
/// </remarks>
public sealed class ClientAddressTrustOptions
{
    /// <summary>
    /// Gets or sets a value indicating whether clients connect to this host directly, with no reverse proxy in front, so the address of
    /// the connection is the client address. The default is <see langword="false"/>.
    /// <see cref="AspNetCoreForwardedHeadersExtensions.AddConfiguredTrustedForwardedHeaders(Microsoft.Extensions.DependencyInjection.IServiceCollection, Microsoft.Extensions.Configuration.IConfiguration)"/>
    /// reads it from the <c>DirectClientConnections</c> setting of the forwarded-headers section.
    /// </summary>
    public bool DirectClientConnections { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the host trusts at least one reverse proxy address or network to supply the client
    /// address. The default is <see langword="false"/>.
    /// <see cref="AspNetCoreForwardedHeadersExtensions.AddConfiguredTrustedForwardedHeaders(Microsoft.Extensions.DependencyInjection.IServiceCollection, Microsoft.Extensions.Configuration.IConfiguration)"/>
    /// sets it when the <c>KnownProxies</c> or <c>KnownNetworks</c> setting has an entry; a host that configures forwarded headers
    /// in code sets it itself.
    /// </summary>
    public bool TrustedProxyConfigured { get; set; }

    /// <summary>
    /// Gets the names of the host's own features that depend on the client address. The SharedKernel remote-address rate-limit
    /// policies are counted without being listed here.
    /// </summary>
    public ISet<string> Consumers { get; } = new HashSet<string>(StringComparer.Ordinal);
}
