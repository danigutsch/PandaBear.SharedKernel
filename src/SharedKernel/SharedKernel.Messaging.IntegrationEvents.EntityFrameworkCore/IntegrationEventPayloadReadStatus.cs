namespace SharedKernel.Messaging.IntegrationEvents.EntityFrameworkCore;

/// <summary>Describes the outcome of a bounded payload read.</summary>
public enum IntegrationEventPayloadReadStatus
{
    /// <summary>No readable row matches the requested identity.</summary>
    NotFound = 0,

    /// <summary>The row exists and its stored payload fits within the requested bound.</summary>
    Found = 1,

    /// <summary>The row exists and its stored payload exceeds the requested bound, so the body was not read.</summary>
    TooLarge = 2,
}
