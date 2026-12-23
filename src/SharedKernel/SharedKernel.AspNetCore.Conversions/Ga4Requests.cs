namespace SharedKernel.AspNetCore.Conversions;

/// <summary>Builds the Measurement Protocol requests of a batch of events.</summary>
internal static class Ga4Requests
{
    /// <summary>
    /// Groups events by browser, advertising consent and user data, keeping their order, and splits each group into requests of at most
    /// 25 events. The hashed e-mail address and phone number are part of a request only when the visitor consented to Marketing.
    /// </summary>
    /// <param name="deliveries">The events.</param>
    /// <returns>The requests.</returns>
    public static IEnumerable<Ga4Request> Of(IEnumerable<ConversionDelivery> deliveries) =>
        deliveries
            .Where(static delivery => Ga4ClientId.Of(delivery.GaCookie) is not null)
            .GroupBy(static delivery => (
                ClientId: Ga4ClientId.Of(delivery.GaCookie)!,
                delivery.MarketingGranted,
                Email: delivery.MarketingGranted ? delivery.Event.GoogleHashedEmail : null,
                Phone: delivery.MarketingGranted ? delivery.Event.GoogleHashedPhone : null))
            .SelectMany(static group => group.Chunk(Ga4Request.MaximumEvents).Select(chunk => new Ga4Request
            {
                ClientId = group.Key.ClientId,
                Consent = new Ga4Consent
                {
                    AdUserData = group.Key.MarketingGranted ? Ga4Consent.Granted : Ga4Consent.Denied,
                    AdPersonalization = group.Key.MarketingGranted ? Ga4Consent.Granted : Ga4Consent.Denied,
                },
                UserData = Ga4UserData.Of(group.Key.Email, group.Key.Phone),
                Events = chunk.Select(static delivery => Event(delivery.Event)).ToArray(),
            }));

    private static Ga4Event Event(ConversionEvent conversion) => new()
    {
        Name = conversion.Name,
        TimestampMicros = conversion.Time.ToUnixTimeMilliseconds() * 1000,
        Parameters = new Ga4EventParameters { Value = conversion.Value, Currency = conversion.Currency, EventId = conversion.EventId },
    };
}
