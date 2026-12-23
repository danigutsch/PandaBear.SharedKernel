using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;
using SharedKernel.Privacy;

namespace SharedKernel.AspNetCore.Consent;

/// <summary>Computes the consent state of a request from the consent cookie, the privacy signals and the privacy catalog.</summary>
internal sealed class ConsentAccessor(PrivacyCatalog catalog, IOptions<ConsentOptions> options) : IConsentAccessor
{
    private static readonly object StateKey = new();

    /// <inheritdoc />
    public ConsentState GetState(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (context.Items.TryGetValue(StateKey, out var cached) && cached is ConsentState state)
        {
            return state;
        }

        state = Compute(context.Request);
        context.Items[StateKey] = state;
        return state;
    }

    private ConsentState Compute(HttpRequest request)
    {
        var settings = options.Value;
        var needed = catalog.CategoriesRequiringConsent;
        var withoutConsent = catalog.Declarations.Select(static declaration => declaration.Category).Except(needed).Append(ConsentCategory.StrictlyNecessary);

        if (request.Cookies.TryGetValue(settings.CookieName, out var raw) && ConsentCookie.TryRead(raw, catalog.Version, out var chosen, out var decidedAt, out var recordId))
        {
            return new ConsentState(chosen.Intersect(needed).Concat(withoutConsent), catalog.Version, decidedAt, decisionNeeded: false, privacySignal: false, recordId);
        }

        if (settings.HonorPrivacySignals && PrivacySignals.IsPresent(request))
        {
            return new ConsentState([ConsentCategory.StrictlyNecessary], catalog.Version, decidedAt: null, decisionNeeded: false, privacySignal: true);
        }

        return new ConsentState(withoutConsent, catalog.Version, decidedAt: null, decisionNeeded: catalog.RequiresConsent, privacySignal: false);
    }
}
