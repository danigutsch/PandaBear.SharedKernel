using SharedKernel.InputNormalization;
using SharedKernel.Results;

namespace SharedKernel.ContentRights;

/// <summary>An immutable record of who changed a content credit, how and when.</summary>
/// <remarks>
/// Audit records are retained when a credit is withdrawn or revised. They carry an opaque actor identifier and no
/// credit text, so they are not part of any public output.
/// </remarks>
public sealed class ContentCreditAuditRecord
{
    /// <summary>The longest accepted actor identifier, in UTF-16 code units.</summary>
    public const int MaxActorIdLength = 256;

    private ContentCreditAuditRecord(Guid subjectId, ContentCreditOperation operation, string actorId, DateTimeOffset occurredAt)
    {
        Id = Guid.CreateVersion7(occurredAt);
        SubjectId = subjectId;
        Operation = operation;
        ActorId = actorId;
        OccurredAt = occurredAt;
    }

    /// <summary>Required by object-relational mappers; do not call.</summary>
    private ContentCreditAuditRecord()
    {
        ActorId = string.Empty;
    }

    /// <summary>Gets the audit record identifier.</summary>
    public Guid Id
    {
        get; private init;
    }

    /// <summary>Gets the content item whose credit changed.</summary>
    public Guid SubjectId
    {
        get; private init;
    }

    /// <summary>Gets the audited operation.</summary>
    public ContentCreditOperation Operation
    {
        get; private init;
    }

    /// <summary>Gets the opaque authenticated actor identifier.</summary>
    public string ActorId
    {
        get; private init;
    }

    /// <summary>Gets when the operation took place.</summary>
    public DateTimeOffset OccurredAt
    {
        get; private init;
    }

    /// <summary>Creates an audit record for a completed content credit operation.</summary>
    /// <param name="subjectId">The content item whose credit changed.</param>
    /// <param name="operation">The completed operation.</param>
    /// <param name="actorId">The opaque authenticated actor identifier.</param>
    /// <param name="occurredAt">When the operation took place.</param>
    /// <returns>The audit record, or a validation failure for a missing or oversized actor.</returns>
    /// <exception cref="ArgumentException"><paramref name="subjectId"/> is empty.</exception>
    public static Result<ContentCreditAuditRecord> Create(Guid subjectId, ContentCreditOperation operation, string actorId, DateTimeOffset occurredAt)
    {
        if (subjectId == Guid.Empty)
        {
            throw new ArgumentException("An audit record requires a content item identifier.", nameof(subjectId));
        }

        if (!Enum.IsDefined(operation))
        {
            throw new ArgumentOutOfRangeException(nameof(operation), operation, "The content credit operation is not defined.");
        }

        return !BoundedIdentifier.IsValid(actorId, MaxActorIdLength)
            ? ContentCreditErrors.InvalidActor()
            : Result.Ok(new ContentCreditAuditRecord(subjectId, operation, actorId, occurredAt));
    }
}
