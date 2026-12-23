using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Primitives;
using Microsoft.Net.Http.Headers;
using SharedKernel.Privacy;

namespace SharedKernel.AspNetCore.Consent;

/// <summary>Marks a response whose content follows the visitor's consent, so a cache never serves it to a visitor who chose otherwise.</summary>
public static class ConsentResponseExtensions
{
    private static readonly string[] ConsentHeaders = [HeaderNames.Cookie, "Sec-GPC", "DNT"];

    /// <summary>
    /// Adds <c>Cookie</c>, <c>Sec-GPC</c> and <c>DNT</c> to the <c>Vary</c> header of the response, keeping the values it already has and
    /// adding none twice. Call it from everything that renders by <see cref="ConsentState" />: the consent cookie and the two privacy
    /// signals decide that state, and <c>UseDefaultPublicCaching</c> leaves a response that varies by <c>Cookie</c> out of shared caches.
    /// </summary>
    /// <param name="context">The request.</param>
    /// <exception cref="ArgumentNullException"><paramref name="context"/> is <see langword="null"/>.</exception>
    /// <remarks>
    /// It does nothing when no declaration of the <see cref="PrivacyCatalog" /> requires consent, because every visitor then gets the same
    /// content, when the response has already started, or when the response varies by <c>*</c>.
    /// <see cref="IConsentAccessor.GetState" /> never calls it: reading the state, as a server-side sender does, does not change the response.
    /// </remarks>
    public static void VaryByConsent(this HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (context.Response.HasStarted || !context.RequestServices.GetRequiredService<PrivacyCatalog>().RequiresConsent)
        {
            return;
        }

        var fields = context.Response.Headers.Vary
            .SelectMany(static value => (value ?? string.Empty).Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
            .ToList();
        if (fields.Contains("*"))
        {
            return;
        }

        var missing = ConsentHeaders.Where(header => !fields.Contains(header, StringComparer.OrdinalIgnoreCase)).ToArray();
        if (missing.Length > 0)
        {
            context.Response.Headers.Vary = new StringValues(string.Join(", ", fields.Concat(missing)));
        }
    }
}
