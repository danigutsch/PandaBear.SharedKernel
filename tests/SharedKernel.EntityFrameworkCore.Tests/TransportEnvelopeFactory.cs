using SharedKernel.Messaging;
using SharedKernel.Messaging.IntegrationEvents.CloudEvents;

namespace SharedKernel.EntityFrameworkCore.Tests;

/// <summary>Builds integration event envelopes for transport tests.</summary>
internal static class TransportEnvelopeFactory
{
    /// <summary>Creates a JSON CloudEvents envelope for the <c>admin.tour.created</c> event with the given identifier and the current UTC time.</summary>
    /// <param name="eventId">The identifier assigned to the envelope.</param>
    /// <param name="extensionAttributesJson">The optional serialized extension attributes.</param>
    /// <param name="payload">The stored payload text; the default is an empty JSON object.</param>
    /// <returns>The envelope with the requested payload.</returns>
    public static EventEnvelope Create(string eventId, string? extensionAttributesJson = null, string? payload = "{}") => new(
        CloudEventConstants.Spec,
        CloudEventConstants.SpecVersion,
        eventId,
        new Uri("urn:test:admin"),
        "admin.tour.created",
        1,
        TimeProvider.System.GetUtcNow(),
        null,
        "application/json",
        null,
        payload,
        EventPayloadEncoding.Json,
        extensionAttributesJson);
}
