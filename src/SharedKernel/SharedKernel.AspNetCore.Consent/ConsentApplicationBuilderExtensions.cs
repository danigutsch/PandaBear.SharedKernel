using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace SharedKernel.AspNetCore.Consent;

/// <summary>Adds the consent cookie audit to the pipeline and maps the consent endpoints.</summary>
public static class ConsentApplicationBuilderExtensions
{
    /// <summary>
    /// Audits every <c>Set-Cookie</c> of a response against the privacy catalog. In the Development and Testing environments a cookie
    /// that no declaration covers throws; elsewhere it is counted and its name is logged once. A cookie whose category the visitor did
    /// not grant is removed from the response and counted.
    /// </summary>
    /// <param name="app">The application.</param>
    /// <returns>The same application.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="app"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException"><c>AddConsent</c> was not called.</exception>
    /// <remarks>Place it first, before every middleware that can set a cookie, so it sees the final response.</remarks>
    public static IApplicationBuilder UseConsent(this IApplicationBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        var services = app.ApplicationServices;
        EnsureRegistered(services, nameof(UseConsent));
        CookieAudit? audit = null;
        return app.Use(async (context, next) => await (audit ??= services.GetRequiredService<CookieAudit>()).Invoke(context, next).ConfigureAwait(false));
    }

    /// <summary>
    /// Maps the endpoints that record the visitor's decision under <see cref="ConsentOptions.EndpointPrefix"/>:
    /// <c>POST /accept</c>, <c>POST /reject</c> and <c>POST /save</c> (with one <c>categories</c> form value per accepted category).
    /// Each validates the antiforgery token, writes the consent cookie, and answers 303 to the form's <c>returnUrl</c> when it is a local
    /// path, otherwise to <see cref="ConsentOptions.DefaultReturnPath"/>; it never redirects to another site.
    /// </summary>
    /// <param name="endpoints">The route builder.</param>
    /// <returns>The same route builder.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="endpoints"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException"><c>AddConsent</c> was not called.</exception>
    public static IEndpointRouteBuilder MapConsent(this IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);

        EnsureRegistered(endpoints.ServiceProvider, nameof(MapConsent));
        ConsentEndpoints.Map(endpoints, endpoints.ServiceProvider.GetRequiredService<IOptions<ConsentOptions>>().Value.EndpointPrefix);
        return endpoints;
    }

    private static void EnsureRegistered(IServiceProvider services, string caller)
    {
        if (services.GetService<IServiceProviderIsService>()?.IsService(typeof(ConsentRegistered)) != true)
        {
            throw new InvalidOperationException($"Call builder.{nameof(ConsentHostApplicationBuilderExtensions.AddConsent)}(...) before app.{caller}().");
        }
    }
}
