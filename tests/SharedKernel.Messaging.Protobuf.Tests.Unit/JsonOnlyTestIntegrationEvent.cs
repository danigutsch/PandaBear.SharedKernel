using SharedKernel.Messaging.IntegrationEvents;

namespace SharedKernel.Messaging.Protobuf.Tests.Unit;

/// <summary>An integration event that is not a Protobuf message.</summary>
/// <param name="EventId">The event identifier.</param>
/// <param name="OccurredAt">The time the event occurred.</param>
internal sealed record JsonOnlyTestIntegrationEvent(Guid EventId, DateTimeOffset OccurredAt) : IIntegrationEvent
{
    /// <summary>Gets the event type "test.json.created".</summary>
    public static string EventType => "test.json.created";

    /// <summary>Gets the event version 1.</summary>
    public static int EventVersion => 1;
}
