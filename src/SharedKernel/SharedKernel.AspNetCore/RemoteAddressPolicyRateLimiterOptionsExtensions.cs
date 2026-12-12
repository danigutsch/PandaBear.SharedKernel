using Microsoft.AspNetCore.RateLimiting;

namespace SharedKernel.AspNetCore;

/// <summary>Puts a rate-limit policy that partitions by the remote address under the startup check of <see cref="ClientAddressTrustOptions"/>.</summary>
public static class RemoteAddressPolicyRateLimiterOptionsExtensions
{
    /// <summary>
    /// Declares that a policy partitions by the remote address, so the startup check of <see cref="ClientAddressTrustOptions"/> counts it
    /// as a feature that depends on the client address. It does not add or change the policy. The remote-address policies of
    /// <c>PandaBear.SharedKernel.AspNetCore.RateLimiting</c> declare themselves; call it for an application-owned policy.
    /// </summary>
    /// <param name="options">The rate limiter options the policy belongs to.</param>
    /// <param name="policyName">The policy name.</param>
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
}
