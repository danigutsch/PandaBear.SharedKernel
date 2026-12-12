using SharedKernel.Messaging.IntegrationEvents;

namespace SharedKernel.Testing.Tests;

/// <summary>Integration event fixture for the capturing outbox tests.</summary>
/// <param name="EventId">Unique identifier of the event instance.</param>
/// <param name="OccurredAt">Moment the event occurred.</param>
/// <param name="Name">Name of the opened tour.</param>
internal sealed record TourOpenedIntegrationEvent(Guid EventId, DateTimeOffset OccurredAt, string Name) : IIntegrationEvent
{
    /// <summary>Gets the stable event type identifier.</summary>
    public static string EventType => "testing.tour.opened";

    /// <summary>Gets the contract version, always 1.</summary>
    public static int EventVersion => 1;

    /// <summary>Creates an event with a new identifier and the given name.</summary>
    /// <param name="name">Name of the opened tour.</param>
    public static TourOpenedIntegrationEvent Create(string name) =>
        new(Guid.CreateVersion7(), new DateTimeOffset(2026, 7, 1, 9, 0, 0, TimeSpan.Zero), name);
}
