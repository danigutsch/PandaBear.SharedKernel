using SharedKernel.Results;

namespace SharedKernel.ContentRights;

/// <summary>Records, approves, publishes and withdraws content credits, auditing every change.</summary>
/// <remarks>
/// The API restricts these operations to administrators. One administrator may complete every step; the workflow
/// does not require a second reviewer. Each change is saved with its audit record, and withdrawal keeps the audit.
/// </remarks>
/// <param name="credits">The credit store.</param>
/// <param name="subjects">The lookup that confirms a credited content item exists.</param>
/// <param name="timeProvider">The clock for audit times.</param>
public sealed class ContentCreditReviewService(IContentCreditStore credits, IContentCreditSubjects subjects, TimeProvider timeProvider)
{
    /// <summary>Gets a content item's credit with its audit history.</summary>
    /// <param name="subjectId">The credited content item.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The credit review, or not found when no credit is recorded.</returns>
    public async Task<Result<ContentCreditReview>> Get(Guid subjectId, CancellationToken ct)
    {
        var credit = await credits.GetCredit(subjectId, ct).ConfigureAwait(false);
        return credit is null
            ? ContentCreditErrors.NotRecorded().ConvertError<ContentCreditReview>()
            : Result.Ok(new ContentCreditReview(credit, await credits.ListAudit(subjectId, ct).ConfigureAwait(false)));
    }

    /// <summary>Records or revises a content item's credit. The credit is private until approved and published.</summary>
    /// <param name="subjectId">The credited content item.</param>
    /// <param name="fields">The reviewed credit fields.</param>
    /// <param name="isExpectedVersion">Returns whether the administrator changed this version of the credit, or null when there was no credit to change.</param>
    /// <param name="actorId">The opaque identifier of the administrator.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>
    /// The credit review, a not-found or validation failure, or a conflict when the credit is not the version that the administrator changed.
    /// </returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="fields"/> is <see langword="null"/>.</exception>
    public async Task<Result<ContentCreditReview>> Record(
        Guid subjectId, ContentCreditFields fields, Func<long, bool>? isExpectedVersion, string actorId, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(fields);

        if (subjectId == Guid.Empty || !await subjects.Exists(subjectId, ct).ConfigureAwait(false))
        {
            return ContentCreditErrors.SubjectNotFound().ConvertError<ContentCreditReview>();
        }

        var credit = await credits.GetCredit(subjectId, ct).ConfigureAwait(false);
        if (credit is null)
        {
            if (isExpectedVersion is not null)
            {
                // WHY: The administrator changed a credit that is not recorded, so no version of it can match.
                return ContentCreditErrors.ChangedSinceRead().ConvertError<ContentCreditReview>();
            }

            var recorded = ContentCredit.Record(subjectId, fields);
            if (recorded.IsFailure)
            {
                return recorded.ConvertError<ContentCredit, ContentCreditReview>();
            }

            return await Change(recorded.Value, static _ => Result.Ok(), ContentCreditOperation.Record, actorId, ct).ConfigureAwait(false);
        }

        return isExpectedVersion is null
            ? ContentCreditErrors.VersionRequired().ConvertError<ContentCreditReview>()
            : await ChangeExpected(credit, isExpectedVersion, current => current.Revise(fields), ContentCreditOperation.Record, actorId, ct).ConfigureAwait(false);
    }

    /// <summary>Approves a content item's recorded credit.</summary>
    /// <param name="subjectId">The credited content item.</param>
    /// <param name="isExpectedVersion">Returns whether the administrator reviewed this version of the credit.</param>
    /// <param name="actorId">The opaque identifier of the administrator.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The credit review, or a not-found or conflict failure.</returns>
    public async Task<Result<ContentCreditReview>> Approve(Guid subjectId, Func<long, bool> isExpectedVersion, string actorId, CancellationToken ct) =>
        await Transition(subjectId, isExpectedVersion, credit => credit.Approve(), ContentCreditOperation.Approve, actorId, ct).ConfigureAwait(false);

    /// <summary>Publishes a content item's approved credit.</summary>
    /// <param name="subjectId">The credited content item.</param>
    /// <param name="isExpectedVersion">Returns whether the administrator reviewed this version of the credit.</param>
    /// <param name="actorId">The opaque identifier of the administrator.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The credit review, or a not-found or conflict failure.</returns>
    public async Task<Result<ContentCreditReview>> Publish(Guid subjectId, Func<long, bool> isExpectedVersion, string actorId, CancellationToken ct) =>
        await Transition(subjectId, isExpectedVersion, credit => credit.Publish(), ContentCreditOperation.Publish, actorId, ct).ConfigureAwait(false);

    /// <summary>Withdraws a content item's credit from public output and keeps its audit history.</summary>
    /// <param name="subjectId">The credited content item.</param>
    /// <param name="isExpectedVersion">Returns whether the administrator reviewed this version of the credit.</param>
    /// <param name="actorId">The opaque identifier of the administrator.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The credit review, or a not-found or conflict failure.</returns>
    public async Task<Result<ContentCreditReview>> Withdraw(Guid subjectId, Func<long, bool> isExpectedVersion, string actorId, CancellationToken ct) =>
        await Transition(subjectId, isExpectedVersion, credit => credit.Withdraw(), ContentCreditOperation.Withdraw, actorId, ct).ConfigureAwait(false);

    private async Task<Result<ContentCreditReview>> Transition(
        Guid subjectId, Func<long, bool> isExpectedVersion, Func<ContentCredit, Result> change, ContentCreditOperation operation, string actorId, CancellationToken ct)
    {
        var credit = await credits.GetCredit(subjectId, ct).ConfigureAwait(false);
        return credit is null
            ? ContentCreditErrors.NotRecorded().ConvertError<ContentCreditReview>()
            : await ChangeExpected(credit, isExpectedVersion, change, operation, actorId, ct).ConfigureAwait(false);
    }

    private async Task<Result<ContentCreditReview>> ChangeExpected(
        ContentCredit credit, Func<long, bool> isExpectedVersion, Func<ContentCredit, Result> change, ContentCreditOperation operation, string actorId, CancellationToken ct) =>
        isExpectedVersion(credit.Version)
            ? await Change(credit, change, operation, actorId, ct).ConfigureAwait(false)
            : ContentCreditErrors.ChangedSinceRead().ConvertError<ContentCreditReview>();

    private async Task<Result<ContentCreditReview>> Change(
        ContentCredit credit, Func<ContentCredit, Result> change, ContentCreditOperation operation, string actorId, CancellationToken ct)
    {
        var audit = ContentCreditAuditRecord.Create(credit.SubjectId, operation, actorId, timeProvider.GetUtcNow());
        if (audit.IsFailure)
        {
            return audit.ConvertError<ContentCreditAuditRecord, ContentCreditReview>();
        }

        var changed = change(credit);
        if (changed.IsFailure)
        {
            return changed.ConvertError<ContentCreditReview>();
        }

        var saved = await credits.Save(credit, audit.Value, ct).ConfigureAwait(false);
        return saved.IsFailure
            ? saved.ConvertError<ContentCreditReview>()
            : Result.Ok(new ContentCreditReview(credit, await credits.ListAudit(credit.SubjectId, ct).ConfigureAwait(false)));
    }
}
