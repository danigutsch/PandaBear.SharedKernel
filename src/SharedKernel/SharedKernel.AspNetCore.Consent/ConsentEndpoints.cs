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
    /// Records the visitor's decision and redirects to a local path. When a record store is registered and does not store a decision
    /// that grants a category, no consent is stored: the consent cookie is not written, one the browser sent is expired, and the
    /// visitor is asked again. A decision that grants nothing is always stored in the cookie.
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
        var decidedAt = services.GetRequiredService<TimeProvider>().GetUtcNow();
        var recorder = services.GetRequiredService<ConsentRecorder>();
        var recordId = await recorder.Record(catalog.Version, granted, ActionOf(decision), decidedAt, context.RequestAborted).ConfigureAwait(false);
        if (recorder.HasStore && recordId is null && granted.Length > 0)
        {
            ConsentCookie.Expire(context, options);
        }
        else
        {
            ConsentCookie.Write(context.Response, options, catalog.Version, granted, decidedAt, recordId);
            ExpireWithdrawn(context, catalog, granted);
        }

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

    /// <summary>
    /// Expires, on path <c>/</c>, each cookie the request sent that the catalog covers and whose category the decision did not grant. A
    /// cookie that a third-party script set on a parent domain is not removed: the browser matches the domain, and this code does not know it.
    /// </summary>
    private static void ExpireWithdrawn(HttpContext context, PrivacyCatalog catalog, ConsentCategory[] granted)
    {
        var expiry = new CookieOptions { Path = "/", Secure = true, SameSite = Microsoft.AspNetCore.Http.SameSiteMode.Lax };
        foreach (var name in context.Request.Cookies.Keys)
        {
            var declared = name.Length == 0 ? null : catalog.FindCookie(name);
            if (declared is { Category: not ConsentCategory.StrictlyNecessary } && !granted.Contains(declared.Category))
            {
                context.Response.Cookies.Delete(name, expiry);
            }
        }
    }

    private static ConsentAction ActionOf(string decision) => decision switch
    {
        ConsentTelemetry.AcceptAllDecision => ConsentAction.AcceptAll,
        ConsentTelemetry.RejectAllDecision => ConsentAction.RejectAll,
        _ => ConsentAction.Selection,
    };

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
