using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace SharedKernel.AspNetCore.Authentication.Tests.Component;

/// <summary>Builds the authorization options that a permission policy registration produces.</summary>
internal static class PermissionPolicyTestOptions
{
    /// <summary>Applies a registration to a new service collection and resolves the resulting options.</summary>
    /// <param name="configure">Registers policies on the authorization builder.</param>
    /// <returns>The resolved authorization options.</returns>
    internal static AuthorizationOptions Configure(Action<AuthorizationBuilder> configure)
    {
        var services = new ServiceCollection();
        configure(services.AddAuthorizationBuilder());
        using var provider = services.BuildServiceProvider();
        return provider.GetRequiredService<IOptions<AuthorizationOptions>>().Value;
    }
}
