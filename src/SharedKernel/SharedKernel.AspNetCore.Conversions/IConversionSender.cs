using Microsoft.AspNetCore.Http;

namespace SharedKernel.AspNetCore.Conversions;

/// <summary>Sends a conversion event to every configured target for which the visitor consented, without waiting.</summary>
public interface IConversionSender
{
    /// <summary>
    /// Queues the event for every target whose category the visitor consented to; for the others the event is dropped and counted as
    /// <see cref="ConversionTelemetry.NoConsentReason"/>. It never waits for a target and never fails the request because of one.
    /// </summary>
    /// <param name="context">The visitor's request, which carries the consent and the first-party cookies.</param>
    /// <param name="conversion">The event.</param>
    /// <exception cref="ArgumentNullException"><paramref name="context"/> or <paramref name="conversion"/> is <see langword="null"/>.</exception>
    void Send(HttpContext context, ConversionEvent conversion);
}
