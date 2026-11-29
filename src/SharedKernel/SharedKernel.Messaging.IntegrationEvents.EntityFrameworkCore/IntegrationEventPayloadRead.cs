namespace SharedKernel.Messaging.IntegrationEvents.EntityFrameworkCore;

/// <summary>The result of a bounded payload read: a status, the row metadata, and the body when it fits.</summary>
/// <remarks>The payload can hold personal data. The type does not include it in <see cref="object.ToString"/>.</remarks>
public sealed class IntegrationEventPayloadRead
{
    private IntegrationEventPayloadRead(
        IntegrationEventPayloadReadStatus status, IntegrationEventPayloadMetadata? metadata, string? payload)
    {
        Status = status;
        Metadata = metadata;
        Payload = payload;
    }

    /// <summary>Gets the read outcome.</summary>
    public IntegrationEventPayloadReadStatus Status { get; }

    /// <summary>
    /// Gets the row metadata for <see cref="IntegrationEventPayloadReadStatus.Found"/> and
    /// <see cref="IntegrationEventPayloadReadStatus.TooLarge"/>, or <see langword="null"/> when nothing was found.
    /// </summary>
    public IntegrationEventPayloadMetadata? Metadata { get; }

    /// <summary>
    /// Gets the stored payload text for <see cref="IntegrationEventPayloadReadStatus.Found"/>, or
    /// <see langword="null"/> when the row stores no payload or the read did not return a body.
    /// </summary>
    public string? Payload { get; }

    /// <summary>Gets the shared result for an absent or unreadable row.</summary>
    internal static IntegrationEventPayloadRead NotFound { get; } =
        new(IntegrationEventPayloadReadStatus.NotFound, metadata: null, payload: null);

    /// <summary>Creates a result that carries the body.</summary>
    /// <param name="metadata">The row metadata.</param>
    /// <param name="payload">The stored payload text, or <see langword="null"/> when none is stored.</param>
    /// <returns>The found result.</returns>
    internal static IntegrationEventPayloadRead Found(IntegrationEventPayloadMetadata metadata, string? payload) =>
        new(IntegrationEventPayloadReadStatus.Found, metadata, payload);

    /// <summary>Creates a result that reports an oversized body without carrying it.</summary>
    /// <param name="metadata">The row metadata, including the stored length.</param>
    /// <returns>The too-large result.</returns>
    internal static IntegrationEventPayloadRead TooLarge(IntegrationEventPayloadMetadata metadata) =>
        new(IntegrationEventPayloadReadStatus.TooLarge, metadata, payload: null);
}
