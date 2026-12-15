using SharedKernel.Results;

namespace SharedKernel.ContentRights.Tests.Unit;

/// <summary>A credit store and subject lookup that keep everything in memory.</summary>
internal sealed class MemoryContentCreditStore : IContentCreditStore, IContentCreditSubjects
{
    private readonly Dictionary<Guid, ContentCredit> credits = [];
    private readonly List<ContentCreditAuditRecord> audit = [];
    private readonly HashSet<Guid> subjects = [];

    /// <summary>Makes a content item known to the subject lookup.</summary>
    /// <param name="subjectId">The content item.</param>
    public void AddSubject(Guid subjectId) => subjects.Add(subjectId);

    /// <summary>Gets the number of saved audit records.</summary>
    public int AuditCount => audit.Count;

    /// <inheritdoc />
    public ValueTask<bool> Exists(Guid subjectId, CancellationToken ct) => ValueTask.FromResult(subjects.Contains(subjectId));

    /// <inheritdoc />
    public ValueTask<ContentCredit?> GetCredit(Guid subjectId, CancellationToken ct) =>
        ValueTask.FromResult(credits.GetValueOrDefault(subjectId));

    /// <inheritdoc />
    public ValueTask<Result> Save(ContentCredit credit, ContentCreditAuditRecord auditRecord, CancellationToken ct)
    {
        credits[credit.SubjectId] = credit;
        audit.Add(auditRecord);

        return ValueTask.FromResult(Result.Ok());
    }

    /// <inheritdoc />
    public ValueTask<IReadOnlyList<ContentCreditAuditRecord>> ListAudit(Guid subjectId, CancellationToken ct) =>
        ValueTask.FromResult<IReadOnlyList<ContentCreditAuditRecord>>([.. audit.Where(record => record.SubjectId == subjectId)]);

    /// <inheritdoc />
    public ValueTask<IReadOnlyDictionary<Guid, ContentCredit>> ListPublished(IReadOnlyCollection<Guid> subjectIds, CancellationToken ct) =>
        ValueTask.FromResult<IReadOnlyDictionary<Guid, ContentCredit>>(
            credits.Where(pair => subjectIds.Contains(pair.Key) && pair.Value.IsPublished).ToDictionary(pair => pair.Key, pair => pair.Value));
}
