using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Infrastructure;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace SharedKernel.Testing.AspNetCore;

/// <summary>
/// Checks that every endpoint of a started host names a permission or explicitly allows anonymous access, so no endpoint relies on
/// the fallback policy, which admits every authenticated caller.
/// </summary>
public static class EndpointPermissionAssertions
{
    private const string PermissionClaimType = "permission";
    private const string AnyMethod = "ANY";

    /// <summary>Verifies that every endpoint of a started host names a permission, allows anonymous access or is excluded with a reason.</summary>
    /// <remarks>
    /// An endpoint names a permission when its metadata has an <see cref="IAuthorizeData"/> with a <see cref="IAuthorizeData.Policy"/>, as
    /// <c>RequireAuthorization("orders.read")</c> adds, or an <see cref="AuthorizationPolicy"/> that requires the <c>permission</c> claim,
    /// as <c>RequireAuthorization(policy =&gt; policy.RequirePermission("orders.read"))</c> adds. A bare <c>[Authorize]</c>, roles,
    /// authentication schemes and any other inline policy name no permission. The check trusts a policy name; it does not inspect what
    /// the named policy requires.
    /// </remarks>
    /// <param name="services">The services of a started host, such as <c>WebApplicationFactory.Services</c> or <c>IHost.Services</c>.</param>
    /// <param name="exclusions">
    /// The reason for each endpoint that may stay without a permission, by its method and route as the failure message lists it, such
    /// as <c>GET /openapi/{documentName}.json</c>. An exclusion that no such endpoint needs fails the check.
    /// </param>
    /// <exception cref="ArgumentNullException"><paramref name="services"/> is null.</exception>
    /// <exception cref="ArgumentException">An exclusion has no reason.</exception>
    /// <exception cref="InvalidOperationException">
    /// An endpoint names no permission, an exclusion is not needed, or the host has no endpoints, for example because it has not started.
    /// </exception>
    public static void ShouldNamePermissionOnEveryEndpoint(
        this IServiceProvider services,
        IReadOnlyDictionary<string, string>? exclusions)
    {
        ArgumentNullException.ThrowIfNull(services);
        exclusions ??= new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (endpoint, reason) in exclusions)
        {
            if (string.IsNullOrWhiteSpace(reason))
            {
                throw new ArgumentException($"The exclusion of '{endpoint}' has no reason.", nameof(exclusions));
            }
        }

        var endpoints = services.GetRequiredService<EndpointDataSource>().Endpoints;
        if (endpoints.Count == 0)
        {
            throw new InvalidOperationException("The host has no endpoints to check. Start it before the check.");
        }

        var unprotected = endpoints.Where(static endpoint => !NamesPermissionOrIsAnonymous(endpoint)).Select(Describe).ToArray();
        var offending = unprotected.Except(exclusions.Keys, StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
        var stale = exclusions.Keys.Except(unprotected, StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
        if (offending.Length == 0 && stale.Length == 0)
        {
            return;
        }

        var message = new StringBuilder();
        AppendList(
            message,
            offending,
            "Endpoints that name no permission and do not allow anonymous access. Name a permission policy with RequireAuthorization, call AllowAnonymous, or exclude the endpoint with a reason:");
        AppendList(
            message,
            [.. stale.Select(endpoint => $"{endpoint} ({exclusions[endpoint]})")],
            "Exclusions that match no endpoint that needs one. Remove them:");
        throw new InvalidOperationException(message.ToString());
    }

    /// <summary>Verifies that every endpoint names a permission or allows anonymous access.</summary>
    /// <param name="services">The services of a started host, such as <c>WebApplicationFactory.Services</c> or <c>IHost.Services</c>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="services"/> is null.</exception>
    /// <exception cref="InvalidOperationException">An endpoint names no permission, or the host has no endpoints.</exception>
    public static void ShouldNamePermissionOnEveryEndpoint(this IServiceProvider services) =>
        services.ShouldNamePermissionOnEveryEndpoint(exclusions: null);

    /// <summary>Verifies that every endpoint names a permission or allows anonymous access.</summary>
    /// <param name="services">The services of a started host, such as <c>WebApplicationFactory.Services</c> or <c>IHost.Services</c>.</param>
    /// <param name="userMessage">Why the test expects the assertion to hold; the failure message starts with it.</param>
    /// <exception cref="ArgumentNullException"><paramref name="services"/> or <paramref name="userMessage"/> is null.</exception>
    /// <exception cref="InvalidOperationException">The assertion failed; the message starts with <paramref name="userMessage"/>.</exception>
    public static void ShouldNamePermissionOnEveryEndpoint(this IServiceProvider services, string userMessage) =>
        services.ShouldNamePermissionOnEveryEndpoint(exclusions: null, userMessage);

    /// <summary>Verifies that every endpoint names a permission, allows anonymous access or is excluded with a reason.</summary>
    /// <param name="services">The services of a started host, such as <c>WebApplicationFactory.Services</c> or <c>IHost.Services</c>.</param>
    /// <param name="exclusions">The reason for each endpoint that may stay without a permission, or null for none.</param>
    /// <param name="userMessage">Why the test expects the assertion to hold; the failure message starts with it.</param>
    /// <exception cref="ArgumentNullException"><paramref name="services"/> or <paramref name="userMessage"/> is null.</exception>
    /// <exception cref="ArgumentException">An exclusion has no reason.</exception>
    /// <exception cref="InvalidOperationException">The assertion failed; the message starts with <paramref name="userMessage"/>.</exception>
    public static void ShouldNamePermissionOnEveryEndpoint(
        this IServiceProvider services,
        IReadOnlyDictionary<string, string>? exclusions,
        string userMessage)
    {
        ArgumentNullException.ThrowIfNull(userMessage);
        try
        {
            services.ShouldNamePermissionOnEveryEndpoint(exclusions);
        }
        catch (InvalidOperationException exception)
        {
            throw new InvalidOperationException(userMessage + Environment.NewLine + exception.Message, exception);
        }
    }

    private static bool NamesPermissionOrIsAnonymous(Endpoint endpoint) =>
        endpoint.Metadata.GetMetadata<IAllowAnonymous>() is not null
        || endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>().Any(static data => !string.IsNullOrWhiteSpace(data.Policy))
        || endpoint.Metadata.GetOrderedMetadata<AuthorizationPolicy>().Any(RequiresPermission);

    private static bool RequiresPermission(AuthorizationPolicy policy) =>
        policy.Requirements.OfType<ClaimsAuthorizationRequirement>()
            .Any(static requirement => string.Equals(requirement.ClaimType, PermissionClaimType, StringComparison.Ordinal));

    private static string Describe(Endpoint endpoint)
    {
        var methods = endpoint.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods ?? [];
        var method = methods.Count == 0 ? AnyMethod : string.Join(',', methods.Order(StringComparer.Ordinal));
        var route = endpoint is RouteEndpoint { RoutePattern.RawText: { } pattern } ? "/" + pattern.TrimStart('/') : endpoint.ToString();
        return $"{method} {route}";
    }

    private static void AppendList(StringBuilder message, string[] items, string heading)
    {
        if (items.Length == 0)
        {
            return;
        }

        message.Append(heading).Append('\n');
        foreach (var item in items)
        {
            message.Append("  ").Append(item).Append('\n');
        }
    }
}
