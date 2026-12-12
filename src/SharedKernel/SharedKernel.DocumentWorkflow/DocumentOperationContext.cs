namespace SharedKernel.DocumentWorkflow;

/// <summary>Identifies who performs a lifecycle operation, the request it belongs to, and when it happens.</summary>
public sealed class DocumentOperationContext
{
    /// <summary>Creates the context of one lifecycle operation.</summary>
    /// <param name="actorPseudonym">The host-supplied pseudonym of the authorized actor.</param>
    /// <param name="correlationId">The opaque identifier of the request or job that performs the operation.</param>
    /// <param name="occurredAt">The host's time of the operation; it is stored in UTC.</param>
    /// <exception cref="ArgumentNullException">Thrown when an identifier is null.</exception>
    /// <exception cref="ArgumentException">Thrown when an identifier is blank or longer than 128 characters.</exception>
    public DocumentOperationContext(string actorPseudonym, string correlationId, DateTimeOffset occurredAt)
    {
        ArgumentNullException.ThrowIfNull(actorPseudonym);
        ArgumentNullException.ThrowIfNull(correlationId);
        if (!DocumentIdentifier.IsBounded(actorPseudonym))
        {
            throw new ArgumentException("A bounded actor pseudonym is required.", nameof(actorPseudonym));
        }

        if (!DocumentIdentifier.IsBounded(correlationId))
        {
            throw new ArgumentException("A bounded correlation identifier is required.", nameof(correlationId));
        }

        ActorPseudonym = actorPseudonym;
        CorrelationId = correlationId;
        OccurredAt = occurredAt.ToUniversalTime();
    }

    /// <summary>Gets the pseudonym of the authorized actor.</summary>
    public string ActorPseudonym { get; }

    /// <summary>Gets the opaque identifier of the request or job.</summary>
    public string CorrelationId { get; }

    /// <summary>Gets the UTC time of the operation.</summary>
    public DateTimeOffset OccurredAt { get; }
}
