namespace SharedKernel.AspNetCore.RateLimiting;

/// <summary>
/// Defines an application-owned fixed-window rate-limit policy partitioned by remote IP address.
/// </summary>
/// <param name="Name">The application-owned policy name.</param>
/// <param name="PermitLimit">The maximum number of permitted requests per window.</param>
/// <param name="Window">The fixed window duration.</param>
public sealed record RemoteIpFixedWindowRateLimitPolicy(string Name, int PermitLimit, TimeSpan Window)
{
    /// <summary>
    /// Gets the number of leading bits of an IPv6 address that identify one client, 1 to 128;
    /// <see cref="AspNetCoreRateLimitingExtensions.DefaultIPv6PrefixLength"/> by default. IPv4 and IPv4-mapped addresses stay whole.
    /// </summary>
    public int IPv6PrefixLength { get; init; } = AspNetCoreRateLimitingExtensions.DefaultIPv6PrefixLength;
}
