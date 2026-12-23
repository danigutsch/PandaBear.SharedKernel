using Microsoft.AspNetCore.Http;
using SharedKernel.AspNetCore.Consent;
using SharedKernel.Privacy;

namespace SharedKernel.AspNetCore.Conversions;

/// <summary>
/// Reads the consent of the request, and for each target the visitor consented to puts the event, with only the visitor data of the
/// granted categories, on the target's queue without waiting.
/// </summary>
/// <param name="queues">The queues of the targets.</param>
/// <param name="consent">Tells what the visitor consented to.</param>
/// <param name="metrics">The counter of dropped events.</param>
/// <param name="timeProvider">The clock that ages events.</param>
internal sealed class ConversionSender(ConversionQueues queues, IConsentAccessor consent, ConversionMetrics metrics, TimeProvider timeProvider) : IConversionSender
{
    private const string GaCookieName = "_ga";
    private const string FbpCookieName = "_fbp";
    private const string FbcCookieName = "_fbc";
    private const int MaximumCookieLength = 256;
    private const int MaximumUserAgentLength = 512;

    /// <inheritdoc />
    public void Send(HttpContext context, ConversionEvent conversion)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(conversion);

        if (conversion.Time < timeProvider.GetUtcNow() - ConversionEvent.MaximumAge)
        {
            foreach (var queue in queues.All)
            {
                metrics.Dropped(queue.Name, ConversionTelemetry.ExpiredReason);
            }

            return;
        }

        var state = consent.GetState(context);
        var delivery = Describe(context, conversion, state);
        foreach (var queue in queues.All)
        {
            if (!state.IsGranted(queue.Target.Category))
            {
                metrics.Dropped(queue.Name, ConversionTelemetry.NoConsentReason);
            }
            else if (!queue.Target.CanSend(delivery))
            {
                metrics.Dropped(queue.Name, ConversionTelemetry.NoIdentifierReason);
            }
            else
            {
                queue.Enqueue(delivery);
            }
        }
    }

    private static ConversionDelivery Describe(HttpContext context, ConversionEvent conversion, ConsentState state)
    {
        var analytics = state.IsGranted(ConsentCategory.Analytics);
        var marketing = state.IsGranted(ConsentCategory.Marketing);
        var request = context.Request;
        var userAgent = request.Headers.UserAgent.ToString();
        return new ConversionDelivery
        {
            Event = conversion,
            GaCookie = analytics ? Cookie(request, GaCookieName) : null,
            Fbp = marketing ? Cookie(request, FbpCookieName) : null,
            Fbc = marketing ? Cookie(request, FbcCookieName) : null,
            ClientIp = marketing ? context.Connection.RemoteIpAddress : null,
            UserAgent = marketing && userAgent.Length is > 0 and <= MaximumUserAgentLength ? userAgent : null,
            MarketingGranted = marketing,
        };
    }

    private static string? Cookie(HttpRequest request, string name) =>
        request.Cookies.TryGetValue(name, out var value) && value.Length is > 0 and <= MaximumCookieLength ? value : null;
}
