namespace SharedKernel.Messaging.IntegrationEvents.EntityFrameworkCore;

/// <summary>Describes what a terminal-row purge did.</summary>
public enum IntegrationEventPurgeOutcome
{
    /// <summary>No row has the requested identity, including after an earlier purge.</summary>
    NotFound = 0,

    /// <summary>The terminal row was deleted.</summary>
    Purged = 1,

    /// <summary>The row exists but is not terminal; nothing changed.</summary>
    NotTerminal = 2,
}
