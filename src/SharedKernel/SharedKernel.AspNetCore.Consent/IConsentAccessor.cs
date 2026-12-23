using Microsoft.AspNetCore.Http;

namespace SharedKernel.AspNetCore.Consent;

/// <summary>Reads what the visitor of a request has consented to. Senders and renderers that wait for consent use it.</summary>
public interface IConsentAccessor
{
    /// <summary>Gets the consent state of a request. It is computed once per request and never throws for a missing, stale or tampered cookie.</summary>
    /// <param name="context">The request.</param>
    /// <returns>The state.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="context"/> is <see langword="null"/>.</exception>
    ConsentState GetState(HttpContext context);
}
