using Microsoft.Extensions.DependencyInjection;
using SharedKernel.Privacy;

namespace SharedKernel.AspNetCore.Authentication;

/// <summary>Registers what <c>MapAntiforgeryProtectedSignOut</c> needs.</summary>
public static class AntiforgerySignOutServiceCollectionExtensions
{
    /// <summary>
    /// Registers antiforgery and declares its cookie in the application's privacy catalog as a strictly necessary, first-party cookie.
    /// Call it when the application maps an antiforgery-protected sign-out; an application without one declares nothing.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <returns>The same service collection.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="services"/> is <see langword="null"/>.</exception>
    /// <remarks>
    /// Another package that declares the same antiforgery cookie, such as <c>PandaBear.SharedKernel.AspNetCore.Consent</c>, registers an
    /// equal declaration, so the catalog lists it once.
    /// </remarks>
    public static IServiceCollection AddAntiforgeryProtectedSignOut(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddAntiforgery();
        return services.AddProcessingDeclaration(AntiforgeryCookieDeclaration.Create());
    }
}
