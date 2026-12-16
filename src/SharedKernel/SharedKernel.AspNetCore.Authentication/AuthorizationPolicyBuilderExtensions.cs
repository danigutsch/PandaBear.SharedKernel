using Microsoft.AspNetCore.Authorization;

namespace SharedKernel.AspNetCore.Authentication;

/// <summary>
/// Provides authorization policy helpers for application-owned permissions.
/// </summary>
public static class AuthorizationPolicyBuilderExtensions
{
    /// <summary>
    /// Requires the authenticated principal to have an application-owned permission claim.
    /// </summary>
    /// <param name="builder">The policy builder.</param>
    /// <param name="permission">The required permission value.</param>
    /// <returns>The configured policy builder.</returns>
    /// <exception cref="ArgumentException">Thrown when <paramref name="permission"/> is empty or white-space.</exception>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="builder"/> or <paramref name="permission"/> is <see langword="null"/>.</exception>
    public static AuthorizationPolicyBuilder RequirePermission(this AuthorizationPolicyBuilder builder, string permission)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentException.ThrowIfNullOrWhiteSpace(permission);

        return builder.RequireClaim(ApiAuthenticationDefaults.PermissionClaimType, permission);
    }

    /// <summary>
    /// Adds one policy per permission, named like the permission, that requires the permission claim and, when given,
    /// authenticates with one scheme.
    /// </summary>
    /// <remarks>
    /// Name the scheme when the host registers several bearer schemes without a default (see <see cref="ApiBearerScheme" />): a
    /// policy without a scheme authenticates nothing there and fails closed. Policies that need more than the permission claim
    /// are registered with <c>AddPolicy</c> instead.
    /// </remarks>
    /// <param name="builder">The authorization builder.</param>
    /// <param name="permissions">The permissions. Each one is also the name of its policy.</param>
    /// <param name="authenticationScheme">The scheme that authenticates the policies, or <see langword="null" /> to leave schemes to the host default.</param>
    /// <returns>The authorization builder.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="builder" /> or <paramref name="permissions" /> is <see langword="null" />.</exception>
    /// <exception cref="ArgumentException">A permission is empty, white-space or repeated, or <paramref name="authenticationScheme" /> is empty or white-space.</exception>
    public static AuthorizationBuilder AddPermissionPolicies(
        this AuthorizationBuilder builder,
        IEnumerable<string> permissions,
        string? authenticationScheme = null)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(permissions);
        if (authenticationScheme is not null)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(authenticationScheme);
        }

        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var permission in permissions)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(permission);
            if (!seen.Add(permission))
            {
                throw new ArgumentException($"The permission '{permission}' is listed twice.", nameof(permissions));
            }
        }

        foreach (var permission in seen)
        {
            builder.AddPolicy(permission, policy =>
            {
                if (authenticationScheme is not null)
                {
                    policy.AddAuthenticationSchemes(authenticationScheme);
                }

                policy.RequirePermission(permission);
            });
        }

        return builder;
    }
}
