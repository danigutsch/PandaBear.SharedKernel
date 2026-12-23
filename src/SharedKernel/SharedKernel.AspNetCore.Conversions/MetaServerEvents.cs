namespace SharedKernel.AspNetCore.Conversions;

/// <summary>Maps conversion events to the server events of Meta's Conversions API.</summary>
internal static class MetaServerEvents
{
    /// <summary>Maps an event to a server event.</summary>
    /// <param name="delivery">The event with the visitor's data.</param>
    /// <returns>The server event.</returns>
    public static MetaServerEvent Map(ConversionDelivery delivery)
    {
        var conversion = delivery.Event;
        return new MetaServerEvent
        {
            EventName = conversion.Name,
            EventTime = conversion.Time.ToUnixTimeSeconds(),
            EventId = conversion.EventId,
            EventSourceUrl = conversion.SourceUrl.AbsoluteUri,
            UserData = new MetaUserData
            {
                Email = conversion.HashedEmail is { } email ? [email] : null,
                Phone = conversion.HashedPhone is { } phone ? [phone] : null,
                ClientIpAddress = delivery.ClientIp?.ToString(),
                ClientUserAgent = delivery.UserAgent,
                Fbp = delivery.Fbp,
                Fbc = delivery.Fbc,
            },
            CustomData = conversion is { Value: { } value, Currency: { } currency } ? new MetaCustomData { Value = value, Currency = currency } : null,
        };
    }
}
