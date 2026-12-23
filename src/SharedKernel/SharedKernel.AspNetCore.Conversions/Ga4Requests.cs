namespace SharedKernel.AspNetCore.Conversions;

/// <summary>Builds the Measurement Protocol requests of a batch of events.</summary>
internal static class Ga4Requests
{
    /// <summary>Groups events by browser and advertising consent, keeping their order, and splits each group into requests of at most 25 events.</summary>
    /// <param name="deliveries">The events.</param>
    /// <returns>The requests.</returns>
    public static IEnumerable<Ga4Request> Of(IEnumerable<ConversionDelivery> deliveries) =>
        deliveries
            .Where(static delivery => Ga4ClientId.Of(delivery.GaCookie) is not null)
            .GroupBy(static delivery => (ClientId: Ga4ClientId.Of(delivery.GaCookie)!, delivery.MarketingGranted))
            .SelectMany(static group => group.Chunk(Ga4Request.MaximumEvents).Select(chunk => new Ga4Request
            {
                ClientId = group.Key.ClientId,
                Consent = new Ga4Consent
                {
                    AdUserData = group.Key.MarketingGranted ? Ga4Consent.Granted : Ga4Consent.Denied,
                    AdPersonalization = group.Key.MarketingGranted ? Ga4Consent.Granted : Ga4Consent.Denied,
                },
                Events = chunk.Select(static delivery => Event(delivery.Event)).ToArray(),
            }));

    private static Ga4Event Event(ConversionEvent conversion) => new()
    {
        Name = conversion.Name,
        TimestampMicros = conversion.Time.ToUnixTimeMilliseconds() * 1000,
        Parameters = new Ga4EventParameters { Value = conversion.Value, Currency = conversion.Currency, EventId = conversion.EventId },
    };
}
