using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using SharedKernel.Privacy;

namespace SharedKernel.AspNetCore.Consent;

/// <summary>Stores a visitor's decision: the consent record, the consent cookie, and the cookies of the categories that were not granted.</summary>
internal static class ConsentDecisionWriter
{
    /// <summary>
    /// Records the decision and writes the consent cookie. When a record store is registered and does not store a decision that
    /// grants a category, no consent is stored: the consent cookie is not written, one the browser sent is expired, and the visitor
    /// is asked again. A decision that grants nothing is always stored in the cookie.
    /// </summary>
    /// <param name="context">The request.</param>
    /// <param name="options">The consent options.</param>
    /// <param name="catalog">The privacy catalog.</param>
    /// <param name="decision">One of the decision values of <see cref="ConsentTelemetry"/>.</param>
    /// <param name="granted">The categories the decision grants.</param>
    /// <returns>A task that completes when the decision is stored or refused.</returns>
    public static async Task Write(HttpContext context, ConsentOptions options, PrivacyCatalog catalog, string decision, ConsentCategory[] granted)
    {
        var decidedAt = context.RequestServices.GetRequiredService<TimeProvider>().GetUtcNow();
        var recorder = context.RequestServices.GetRequiredService<ConsentRecorder>();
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
    }

    /// <summary>
    /// Expires, on path <c>/</c>, each cookie the request sent that the catalog covers and whose category the decision did not grant. A
    /// cookie that a third-party script set on a parent domain is not removed: the browser matches the domain, and this code does not know it.
    /// </summary>
    private static void ExpireWithdrawn(HttpContext context, PrivacyCatalog catalog, ConsentCategory[] granted)
    {
        var expiry = new CookieOptions { Path = "/", Secure = true, SameSite = SameSiteMode.Lax };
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
}
