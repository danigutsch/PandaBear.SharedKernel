namespace SharedKernel.Messaging.IntegrationEvents.EntityFrameworkCore;

/// <summary>Materializes one bounded payload projection before it becomes a public read result.</summary>
internal sealed class BoundedPayload
{
    /// <summary>Gets the row metadata, including the stored payload length.</summary>
    public required IntegrationEventPayloadMetadata Metadata { get; init; }

    /// <summary>Gets the stored payload when it fits the bound, otherwise <see langword="null"/>.</summary>
    public required string? Payload { get; init; }
}
