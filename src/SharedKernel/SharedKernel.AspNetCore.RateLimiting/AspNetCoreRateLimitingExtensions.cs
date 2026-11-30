using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.DependencyInjection;

namespace SharedKernel.AspNetCore.RateLimiting;

/// <summary>
/// Provides reusable rate-limiting helpers for ASP.NET Core applications.
/// </summary>
public static class AspNetCoreRateLimitingExtensions
{
    /// <summary>
    /// The number of leading bits of an IPv6 address that the remote-IP policies partition by when no prefix length is given: 64, the
    /// prefix that a site is assigned at least, so every address a client can choose inside it spends one allowance.
    /// </summary>
    public const int DefaultIPv6PrefixLength = 64;

    /// <summary>
    /// Adds a fixed-window rate-limit policy partitioned by remote IP address, with IPv6 clients partitioned by their
    /// /<see cref="DefaultIPv6PrefixLength"/> prefix.
    /// </summary>
    /// <exception cref="ArgumentException">Thrown when <paramref name="policyName"/> is empty or white-space.</exception>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="options"/> or <paramref name="policyName"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="permitLimit"/> is zero or negative or <paramref name="window"/> is zero or negative.</exception>
    /// <remarks>
    /// Applications behind reverse proxies must configure and trust forwarded headers before this policy runs.
    /// Otherwise, the remote IP address may be the proxy address rather than the original client address.
    /// This helper also sets <see cref="RateLimiterOptions.RejectionStatusCode" /> to
    /// <see cref="StatusCodes.Status429TooManyRequests" />.
    /// </remarks>
    /// <param name="options">The rate limiter options to configure.</param>
    /// <param name="policyName">The application-owned policy name.</param>
    /// <param name="permitLimit">The maximum number of permitted requests per window.</param>
    /// <param name="window">The fixed window duration.</param>
    /// <returns>The same <see cref="RateLimiterOptions"/> instance.</returns>
    public static RateLimiterOptions AddRemoteIpFixedWindowPolicy(
        this RateLimiterOptions options,
        string policyName,
        int permitLimit,
        TimeSpan window) =>
        options.AddRemoteIpFixedWindowPolicy(policyName, permitLimit, window, DefaultIPv6PrefixLength);

    /// <summary>
    /// Adds a fixed-window rate-limit policy partitioned by remote IP address, with IPv6 clients partitioned by a prefix of the given
    /// length.
    /// </summary>
    /// <exception cref="ArgumentException">Thrown when <paramref name="policyName"/> is empty or white-space.</exception>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="options"/> or <paramref name="policyName"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// Thrown when <paramref name="permitLimit"/> is zero or negative, <paramref name="window"/> is zero or negative, or
    /// <paramref name="ipv6PrefixLength"/> is not between 1 and 128.
    /// </exception>
    /// <remarks>
    /// <para>
    /// An IPv4 address, and an IPv4-mapped IPv6 address as its IPv4 address, is a partition of its own. Every IPv6 address with the
    /// same first <paramref name="ipv6PrefixLength"/> bits shares one partition, because a client that is assigned a prefix can use
    /// any address in it. Use the length your network assigns to one customer, such as 56 or 48, and 128 only to partition by whole
    /// addresses.
    /// </para>
    /// <para>
    /// Applications behind reverse proxies must configure and trust forwarded headers before this policy runs.
    /// Otherwise, the remote IP address may be the proxy address rather than the original client address.
    /// This helper also sets <see cref="RateLimiterOptions.RejectionStatusCode" /> to
    /// <see cref="StatusCodes.Status429TooManyRequests" />.
    /// </para>
    /// </remarks>
    /// <param name="options">The rate limiter options to configure.</param>
    /// <param name="policyName">The application-owned policy name.</param>
    /// <param name="permitLimit">The maximum number of permitted requests per window.</param>
    /// <param name="window">The fixed window duration.</param>
    /// <param name="ipv6PrefixLength">The number of leading bits of an IPv6 address that identify one client; 1 to 128.</param>
    /// <returns>The same <see cref="RateLimiterOptions"/> instance.</returns>
    public static RateLimiterOptions AddRemoteIpFixedWindowPolicy(
        this RateLimiterOptions options,
        string policyName,
        int permitLimit,
        TimeSpan window,
        int ipv6PrefixLength)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentException.ThrowIfNullOrWhiteSpace(policyName);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(permitLimit);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(window, TimeSpan.Zero);
        ArgumentOutOfRangeException.ThrowIfLessThan(ipv6PrefixLength, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(ipv6PrefixLength, 128);

        options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
        RemoteAddressPolicies.Add(options, policyName);
        options.AddPolicy(policyName, httpContext => RateLimitPartition.GetFixedWindowLimiter(
            RemoteIpPartitionKey(httpContext.Connection.RemoteIpAddress, ipv6PrefixLength),
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = permitLimit,
                Window = window,
                QueueLimit = 0,
                AutoReplenishment = true
            }));

        return options;
    }

    /// <summary>
    /// Adds a fixed-window rate-limit policy partitioned by remote IP address whose allowance every replica of the host spends together
    /// through the registered <see cref="ISharedFixedWindowStore"/>, and sets the rejection status code to 429. IPv6 clients are
    /// partitioned by their /<see cref="DefaultIPv6PrefixLength"/> prefix; see the overload that takes a prefix length.
    /// </summary>
    /// <param name="options">The rate limiter options to configure.</param>
    /// <param name="policyName">The application-owned policy name.</param>
    /// <param name="permitLimit">The maximum number of permitted requests per window and client.</param>
    /// <param name="window">The fixed window duration; at least one millisecond, because stores count windows in milliseconds.</param>
    /// <returns>The same <see cref="RateLimiterOptions"/> instance.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> or <paramref name="policyName"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="policyName"/> is empty or white-space.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="permitLimit"/> is zero or negative, or <paramref name="window"/> is shorter than one millisecond.
    /// </exception>
    public static RateLimiterOptions AddSharedRemoteIpFixedWindowPolicy(
        this RateLimiterOptions options,
        string policyName,
        int permitLimit,
        TimeSpan window) =>
        options.AddSharedRemoteIpFixedWindowPolicy(policyName, permitLimit, window, DefaultIPv6PrefixLength);

    /// <summary>
    /// Adds a fixed-window rate-limit policy partitioned by remote IP address, with IPv6 clients partitioned by a prefix of the given
    /// length, whose allowance every replica of the host spends together through the registered <see cref="ISharedFixedWindowStore"/>,
    /// and sets the rejection status code to 429.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The host must call <see cref="SharedFixedWindowRateLimitingServiceCollectionExtensions.AddSharedFixedWindowRateLimiting"/>, which
    /// a store registration does; otherwise the first request of the policy throws <see cref="InvalidOperationException"/>. Without a
    /// registered store the policy enforces its allowance in each process, as
    /// <see cref="AddRemoteIpFixedWindowPolicy(RateLimiterOptions, string, int, TimeSpan)"/> does, and logs that once. While the store
    /// does not answer, each decision falls back to a process-local fixed window with the same limit: the host stays available, each
    /// replica still limits a client, and each fallback is counted and the outage logged.
    /// </para>
    /// <para>
    /// A refusal from the store reports when the window resets as <see cref="MetadataName.RetryAfter"/>;
    /// <see cref="RateLimitRejectionExtensions.UseNoStoreRetryAfterRejection"/> turns it into a <c>Retry-After</c> header. Store keys are
    /// <c>{policyName}:{digest}</c>, where the digest is the first 128 bits of the SHA-256 hash of the client partition, in lowercase hex,
    /// so the store never holds the address. The digest is not anonymization: the IPv4 address space is small enough to hash in full.
    /// Applications behind reverse proxies must configure and trust forwarded headers before this policy runs.
    /// </para>
    /// <para>
    /// An IPv4 address, and an IPv4-mapped IPv6 address as its IPv4 address, is a partition of its own. Every IPv6 address with the
    /// same first <paramref name="ipv6PrefixLength"/> bits shares one partition and one store key, because a client that is assigned a
    /// prefix can use any address in it.
    /// </para>
    /// </remarks>
    /// <param name="options">The rate limiter options to configure.</param>
    /// <param name="policyName">The application-owned policy name.</param>
    /// <param name="permitLimit">The maximum number of permitted requests per window and client.</param>
    /// <param name="window">The fixed window duration; at least one millisecond, because stores count windows in milliseconds.</param>
    /// <param name="ipv6PrefixLength">The number of leading bits of an IPv6 address that identify one client; 1 to 128.</param>
    /// <returns>The same <see cref="RateLimiterOptions"/> instance.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> or <paramref name="policyName"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="policyName"/> is empty or white-space.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="permitLimit"/> is zero or negative, <paramref name="window"/> is shorter than one millisecond, or
    /// <paramref name="ipv6PrefixLength"/> is not between 1 and 128.
    /// </exception>
    public static RateLimiterOptions AddSharedRemoteIpFixedWindowPolicy(
        this RateLimiterOptions options,
        string policyName,
        int permitLimit,
        TimeSpan window,
        int ipv6PrefixLength)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentException.ThrowIfNullOrWhiteSpace(policyName);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(permitLimit);
        ArgumentOutOfRangeException.ThrowIfLessThan(window, TimeSpan.FromMilliseconds(1));
        ArgumentOutOfRangeException.ThrowIfLessThan(ipv6PrefixLength, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(ipv6PrefixLength, 128);

        options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
        RemoteAddressPolicies.Add(options, policyName);
        options.AddPolicy(policyName, httpContext =>
        {
            var client = RemoteIpPartitionKey(httpContext.Connection.RemoteIpAddress, ipv6PrefixLength);
            var services = httpContext.RequestServices;
            var telemetry = services.GetService<SharedFixedWindowTelemetry>()
                ?? throw new InvalidOperationException(
                    $"Rate-limit policy '{policyName}' needs {nameof(SharedFixedWindowRateLimitingServiceCollectionExtensions.AddSharedFixedWindowRateLimiting)} or a shared fixed-window store registration on the host.");
            var store = services.GetService<ISharedFixedWindowStore>();
            if (store is null)
            {
                telemetry.ProcessLocal(policyName);
                return RateLimitPartition.GetFixedWindowLimiter(client, _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = permitLimit,
                    Window = window,
                    QueueLimit = 0,
                    AutoReplenishment = true
                });
            }

            return RateLimitPartition.Get(client, key => new SharedFixedWindowRateLimiter(
                policyName, SharedStoreKey(policyName, key), permitLimit, window, store, telemetry));
        });

        return options;
    }

    /// <summary>
    /// Declares that an application-owned policy partitions by the remote address, so the startup check of
    /// <see cref="ClientAddressTrustOptions"/> counts it as the SharedKernel remote-address policies are counted. It does not add or
    /// change the policy.
    /// </summary>
    /// <param name="options">The rate limiter options the policy belongs to.</param>
    /// <param name="policyName">The application-owned policy name.</param>
    /// <returns>The same <see cref="RateLimiterOptions"/> instance.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> or <paramref name="policyName"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="policyName"/> is empty or white-space.</exception>
    public static RateLimiterOptions DeclareRemoteAddressPolicy(this RateLimiterOptions options, string policyName)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentException.ThrowIfNullOrWhiteSpace(policyName);

        RemoteAddressPolicies.Add(options, policyName);
        return options;
    }

    // An IPv6 client is its prefix, written as the network address and the prefix length; any other client is its address.
    private static string RemoteIpPartitionKey(IPAddress? remoteIpAddress, int ipv6PrefixLength)
    {
        if (remoteIpAddress is null)
        {
            return "local";
        }

        if (remoteIpAddress.IsIPv4MappedToIPv6)
        {
            return remoteIpAddress.MapToIPv4().ToString();
        }

        if (remoteIpAddress.AddressFamily != AddressFamily.InterNetworkV6 || ipv6PrefixLength == 128)
        {
            return remoteIpAddress.ToString();
        }

        Span<byte> address = stackalloc byte[16];
        remoteIpAddress.TryWriteBytes(address, out _);
        var wholeBytes = ipv6PrefixLength / 8;
        var remainingBits = ipv6PrefixLength % 8;
        if (remainingBits != 0)
        {
            address[wholeBytes] &= (byte)(0xFF << (8 - remainingBits));
            wholeBytes++;
        }

        address[wholeBytes..].Clear();
        return string.Create(CultureInfo.InvariantCulture, $"{new IPAddress(address)}/{ipv6PrefixLength}");
    }

    private static string SharedStoreKey(string policyName, string client)
    {
        Span<byte> digest = stackalloc byte[SHA256.HashSizeInBytes];
        SHA256.HashData(Encoding.UTF8.GetBytes(client), digest);
        return string.Create(CultureInfo.InvariantCulture, $"{policyName}:{Convert.ToHexStringLower(digest[..16])}");
    }

    /// <summary>
    /// Adds fixed-window rate-limit policies partitioned by remote IP address.
    /// </summary>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="options"/> or <paramref name="policies"/> is <see langword="null"/>.</exception>
    /// <remarks>
    /// This helper also sets <see cref="RateLimiterOptions.RejectionStatusCode" /> to
    /// <see cref="StatusCodes.Status429TooManyRequests" /> through each added policy.
    /// </remarks>
    /// <param name="options">The rate limiter options to configure.</param>
    /// <param name="policies">The application-owned rate-limit policy definitions.</param>
    /// <returns>The same <see cref="RateLimiterOptions"/> instance.</returns>
    public static RateLimiterOptions AddRemoteIpFixedWindowPolicies(
        this RateLimiterOptions options,
        IReadOnlyCollection<RemoteIpFixedWindowRateLimitPolicy> policies)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(policies);

        foreach (var policy in policies)
        {
            options.AddRemoteIpFixedWindowPolicy(policy.Name, policy.PermitLimit, policy.Window, policy.IPv6PrefixLength);
        }

        return options;
    }
}
