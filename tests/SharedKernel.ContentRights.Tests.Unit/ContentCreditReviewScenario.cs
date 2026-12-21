namespace SharedKernel.ContentRights.Tests.Unit;

/// <summary>Owns the in-memory store and the review service that a review test starts from.</summary>
internal sealed class ContentCreditReviewScenario
{
    /// <summary>The content item that <see cref="WithSubject"/> makes known.</summary>
    public static readonly Guid SubjectId = Guid.Parse("c3a1f7d2-0b7e-4c87-9a3e-5d2f6b8e1a40");

    /// <summary>The administrator that the recording helpers act as.</summary>
    public const string Actor = "admin-1";

    private ContentCreditReviewScenario(TimeProvider clock)
    {
        Service = new ContentCreditReviewService(Store, Store, clock);
    }

    /// <summary>Gets the store the service saves to.</summary>
    public MemoryContentCreditStore Store { get; } = new();

    /// <summary>Gets the service under test.</summary>
    public ContentCreditReviewService Service { get; }

    /// <summary>Starts with one known content item and no credit.</summary>
    /// <param name="clock">The clock the service reads, or the system clock.</param>
    public static ContentCreditReviewScenario WithSubject(TimeProvider? clock = null)
    {
        var scenario = new ContentCreditReviewScenario(clock ?? TimeProvider.System);
        scenario.Store.AddSubject(SubjectId);
        return scenario;
    }

    /// <summary>Starts with no known content item.</summary>
    public static ContentCreditReviewScenario WithoutSubject() => new(TimeProvider.System);

    /// <summary>Records a valid credit for the known content item, as the administrator did before the test begins.</summary>
    /// <param name="ct">The cancellation token.</param>
    public async Task<ContentCreditReviewScenario> WithRecordedCredit(CancellationToken ct)
    {
        var recorded = await Service.Record(SubjectId, ContentCreditTestFields.Valid(), null, Actor, ct);
        recorded.ShouldBeSuccess();
        return this;
    }
}
