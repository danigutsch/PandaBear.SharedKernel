namespace SharedKernel.Messaging.IntegrationEvents.EntityFrameworkCore;

/// <summary>Describes what <see cref="IntegrationEventOutboxControl.ScheduleRepublish"/> did to an outbox row.</summary>
public enum IntegrationEventRepublishOutcome
{
    /// <summary>No outbox row has the event identifier.</summary>
    NotFound = 0,

    /// <summary>A published row returned to pending publication at the requested time with a fresh attempt count.</summary>
    Republished = 1,

    /// <summary>An unclaimed pending row moved its next publication attempt to the requested time.</summary>
    Rescheduled = 2,

    /// <summary>An unclaimed pending row was already scheduled at the requested time; nothing changed.</summary>
    AlreadyScheduled = 3,

    /// <summary>A relay holds a claim on the pending row; nothing changed. Retry after the claim ends.</summary>
    Claimed = 4,

    /// <summary>
    /// A published row still has a transport delivery for the event in the same context; nothing changed. Republishing
    /// would add a second delivery for a consumer that already holds one. Purge the terminal delivery first.
    /// </summary>
    DeliveryRetained = 5,
}
