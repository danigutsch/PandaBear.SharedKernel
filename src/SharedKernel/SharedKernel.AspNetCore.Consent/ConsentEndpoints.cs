using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.Net.Http.Headers;
using SharedKernel.Privacy;

namespace SharedKernel.AspNetCore.Consent;

/// <summary>The handlers of the accept, reject and save endpoints.</summary>
internal static class ConsentEndpoints
{
    private const string ReturnUrlField = "returnUrl";
    private const string CategoriesField = "categories";

    /// <summary>
    /// Reads the visitor's decision, stores it through <see cref="ConsentDecisionWriter"/> and redirects to a local path.
    /// </summary>
    /// <param name="context">The request.</param>
    /// <param name="decision">One of the decision values of <see cref="ConsentTelemetry"/>.</param>
    /// <returns>A task that completes when the answer is written.</returns>
    public static async Task Handle(HttpContext context, string decision)
    {
        var services = context.RequestServices;
        var antiforgery = services.GetRequiredService<IAntiforgery>();
        if (!context.Request.HasFormContentType || !await antiforgery.IsRequestValidAsync(context).ConfigureAwait(false))
        {
            context.Response.StatusCode = StatusCodes.Status400BadRequest;
            return;
        }

        var form = await context.Request.ReadFormAsync(context.RequestAborted).ConfigureAwait(false);
        var options = services.GetRequiredService<IOptions<ConsentOptions>>().Value;
        var catalog = services.GetRequiredService<PrivacyCatalog>();
        var granted = Granted(decision, form, catalog);
        await ConsentDecisionWriter.Write(context, options, catalog, decision, granted).ConfigureAwait(false);

        services.GetRequiredService<ConsentMetrics>().Decided(decision);

        var target = form[ReturnUrlField].ToString();
        var path = LocalUrl.IsLocalPath(target) ? target : options.DefaultReturnPath;
        context.Response.Headers.CacheControl = "no-store";
        context.Response.StatusCode = StatusCodes.Status303SeeOther;
        context.Response.Headers[HeaderNames.Location] = context.Request.PathBase.ToUriComponent() + path;
    }

    /// <summary>Maps the three endpoints.</summary>
    /// <param name="endpoints">The route builder.</param>
    /// <param name="prefix">The path prefix.</param>
    public static void Map(IEndpointRouteBuilder endpoints, string prefix)
    {
        endpoints.MapPost(prefix + "/accept", static async (HttpContext context) => await Handle(context, ConsentTelemetry.AcceptAllDecision).ConfigureAwait(false));
        endpoints.MapPost(prefix + "/reject", static async (HttpContext context) => await Handle(context, ConsentTelemetry.RejectAllDecision).ConfigureAwait(false));
        endpoints.MapPost(prefix + "/save", static async (HttpContext context) => await Handle(context, ConsentTelemetry.SelectionDecision).ConfigureAwait(false));
    }

    private static ConsentCategory[] Granted(string decision, IFormCollection form, PrivacyCatalog catalog)
    {
        var needed = catalog.CategoriesRequiringConsent;
        if (decision == ConsentTelemetry.AcceptAllDecision)
        {
            return [.. needed];
        }

        if (decision == ConsentTelemetry.RejectAllDecision)
        {
            return [];
        }

        return needed.Where(category => form[CategoriesField].Any(value => string.Equals(value, category.ToString(), StringComparison.OrdinalIgnoreCase))).ToArray();
    }
}
