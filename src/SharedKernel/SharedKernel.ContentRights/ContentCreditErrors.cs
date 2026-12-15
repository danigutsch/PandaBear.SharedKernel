using SharedKernel.Results;

namespace SharedKernel.ContentRights;

/// <summary>Expected failures of the content credit review workflow.</summary>
public static class ContentCreditErrors
{
    /// <summary>Indicates that the supplied credit fields are invalid.</summary>
    /// <param name="errors">The field validation messages.</param>
    /// <returns>A validation result.</returns>
    public static Result<ContentCredit> Invalid(IReadOnlyDictionary<string, string[]> errors) =>
        Result.Invalid<ContentCredit>("Content credit is invalid.", errors);

    /// <summary>Indicates that only a recorded credit can be approved.</summary>
    /// <returns>A conflict result.</returns>
    public static Result NotAwaitingApproval() => Result.Conflict(
        detail: "Only a recorded content credit can be approved.",
        code: "content_credit_not_awaiting_approval");

    /// <summary>Indicates that only an approved credit can be published.</summary>
    /// <returns>A conflict result.</returns>
    public static Result NotApproved() => Result.Conflict(
        detail: "Only an approved content credit can be published.",
        code: "content_credit_not_approved");

    /// <summary>Indicates that the credit is already withdrawn.</summary>
    /// <returns>A conflict result.</returns>
    public static Result AlreadyWithdrawn() => Result.Conflict(
        detail: "The content credit is already withdrawn.",
        code: "content_credit_withdrawn");

    /// <summary>Indicates that a revision of a recorded credit does not name the version it is based on.</summary>
    /// <returns>A conflict result.</returns>
    public static Result VersionRequired() => Result.Conflict(
        detail: "A credit is already recorded for this content item. Read it before you change it.",
        code: "precondition_required");

    /// <summary>Indicates that the credit is no longer the version that the change is based on.</summary>
    /// <returns>A conflict result with the code <see cref="ResultErrorCodes.ConcurrencyConflict"/>.</returns>
    public static Result ChangedSinceRead() => Result.Conflict(
        detail: "This content credit was changed after it was read. Read it again before you change it.",
        code: ResultErrorCodes.ConcurrencyConflict);

    /// <summary>Indicates that another request recorded the first credit of the content item at the same moment.</summary>
    /// <returns>A conflict result with the code <see cref="ResultErrorCodes.ConcurrencyConflict"/>.</returns>
    public static Result RecordedMeanwhile() => Result.Conflict(
        detail: "Another credit was recorded for this content item at the same moment. Read it before you change it.",
        code: ResultErrorCodes.ConcurrencyConflict);

    /// <summary>Indicates that no credit is recorded for the content item.</summary>
    /// <returns>A not-found result.</returns>
    public static Result NotRecorded() => Result.NotFound("No content credit is recorded for this content item.");

    /// <summary>Indicates that the content item does not exist.</summary>
    /// <returns>A not-found result.</returns>
    public static Result SubjectNotFound() => Result.NotFound("The credited content item does not exist.");

    /// <summary>Indicates that the audit actor is missing or too long.</summary>
    /// <returns>A validation result.</returns>
    public static Result<ContentCreditAuditRecord> InvalidActor() => Result.Invalid<ContentCreditAuditRecord>(
        detail: "Content credit audit records require an actor.",
        field: nameof(ContentCreditAuditRecord.ActorId),
        message: $"The actor is required, cannot exceed {ContentCreditAuditRecord.MaxActorIdLength} characters, and cannot have surrounding white space or control or format characters.");
}
