using System.Runtime.CompilerServices;
using Microsoft.AspNetCore.RateLimiting;

namespace SharedKernel.AspNetCore;

/// <summary>
/// Remembers which policies of a <see cref="RateLimiterOptions"/> instance partition by remote address, as
/// <see cref="RemoteAddressPolicyRateLimiterOptionsExtensions.DeclareRemoteAddressPolicy"/> declares them, so the startup check of
/// <see cref="ClientAddressTrustOptions"/> can see them. The options type has no place to keep this.
/// </summary>
internal static class RemoteAddressPolicies
{
    private static readonly ConditionalWeakTable<RateLimiterOptions, List<string>> Names = [];

    /// <summary>Records that a policy of the options partitions by remote address.</summary>
    /// <param name="options">The rate limiter options the policy was added to.</param>
    /// <param name="policyName">The policy name.</param>
    internal static void Add(RateLimiterOptions options, string policyName)
    {
        var names = Names.GetOrCreateValue(options);
        lock (names)
        {
            names.Add(policyName);
        }
    }

    /// <summary>Gets the recorded policy names of the options.</summary>
    /// <param name="options">The rate limiter options.</param>
    /// <returns>The names; empty when none was recorded.</returns>
    internal static string[] Of(RateLimiterOptions options)
    {
        if (!Names.TryGetValue(options, out var names))
        {
            return [];
        }

        lock (names)
        {
            return [.. names];
        }
    }
}
