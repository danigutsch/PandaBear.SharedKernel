using SharedKernel.Results;

namespace SharedKernel.ContentRights.Tests.Unit;

/// <summary>Tests that the review service audits every change and guards each one with the version that the administrator read.</summary>
[Trait(Testing.TestTraitNames.ScopeName, "unit")]
[Trait(Testing.TestTraitNames.CapabilityName, "ContentRights")]
public sealed class ContentCreditReviewServiceTests
{
    private static readonly Guid SubjectId = Guid.Parse("c3a1f7d2-0b7e-4c87-9a3e-5d2f6b8e1a40");
    private const string Actor = "admin-1";

    [Fact]
    public async Task Record_saves_the_credit_with_an_audit_record()
    {
        // Arrange
        var store = new MemoryContentCreditStore();
        store.AddSubject(SubjectId);
        var clock = new FixedTimeProvider(new DateTimeOffset(2026, 12, 15, 9, 0, 0, TimeSpan.Zero));
        var service = new ContentCreditReviewService(store, store, clock);
        var ct = TestContext.Current.CancellationToken;

        // Act
        var review = await service.Record(SubjectId, ContentCreditTestFields.Valid(), null, Actor, ct);

        // Assert
        var value = review.ShouldBeSuccess();
        value.Credit.Status.ShouldBe(ContentCreditStatus.Recorded);
        var record = value.Audit.ShouldHaveSingleItem();
        record.Operation.ShouldBe(ContentCreditOperation.Record);
        record.ActorId.ShouldBe(Actor);
        record.OccurredAt.ShouldBe(clock.GetUtcNow());
    }

    [Fact]
    public async Task Record_of_an_unknown_subject_is_not_found_and_saves_nothing()
    {
        // Arrange
        var store = new MemoryContentCreditStore();
        var service = new ContentCreditReviewService(store, store, TimeProvider.System);
        var ct = TestContext.Current.CancellationToken;

        // Act
        var unknown = await service.Record(SubjectId, ContentCreditTestFields.Valid(), null, Actor, ct);
        var empty = await service.Record(Guid.Empty, ContentCreditTestFields.Valid(), null, Actor, ct);

        // Assert
        unknown.Status.ShouldBe(ResultStatus.NotFound);
        empty.Status.ShouldBe(ResultStatus.NotFound);
        store.AuditCount.ShouldBe(0);
    }

    [Fact]
    public async Task Record_rejects_an_invalid_actor_and_invalid_fields_without_saving()
    {
        // Arrange
        var store = new MemoryContentCreditStore();
        store.AddSubject(SubjectId);
        var service = new ContentCreditReviewService(store, store, TimeProvider.System);
        var ct = TestContext.Current.CancellationToken;

        // Act
        var badActor = await service.Record(SubjectId, ContentCreditTestFields.Valid(), null, " admin‮", ct);
        var badFields = await service.Record(SubjectId, ContentCreditTestFields.Valid() with { CreatorName = " " }, null, Actor, ct);

        // Assert
        badActor.Status.ShouldBe(ResultStatus.Invalid);
        badFields.Status.ShouldBe(ResultStatus.Invalid);
        store.AuditCount.ShouldBe(0);
    }

    [Fact]
    public async Task Record_of_a_recorded_credit_needs_the_version_that_was_read()
    {
        // Arrange
        var store = new MemoryContentCreditStore();
        store.AddSubject(SubjectId);
        var service = new ContentCreditReviewService(store, store, TimeProvider.System);
        var ct = TestContext.Current.CancellationToken;
        var step1 = await service.Record(SubjectId, ContentCreditTestFields.Valid(), null, Actor, ct);
        step1.ShouldBeSuccess();
        var revised = ContentCreditTestFields.Valid() with { CreatorName = "Bruno Lima" };

        // Act
        var withoutVersion = await service.Record(SubjectId, revised, null, Actor, ct);
        var staleVersion = await service.Record(SubjectId, revised, version => version == 7, Actor, ct);
        var currentVersion = await service.Record(SubjectId, revised, version => version == 1, Actor, ct);

        // Assert
        withoutVersion.ShouldBeFailure(ResultStatus.Conflict, "precondition_required");
        staleVersion.ShouldBeFailure(ResultStatus.Conflict, ResultErrorCodes.ConcurrencyConflict);
        currentVersion.ShouldBeSuccess().Credit.CreatorName.ShouldBe("Bruno Lima");
    }

    [Fact]
    public async Task Record_with_a_version_for_a_credit_that_does_not_exist_is_a_conflict()
    {
        // Arrange
        var store = new MemoryContentCreditStore();
        store.AddSubject(SubjectId);
        var service = new ContentCreditReviewService(store, store, TimeProvider.System);
        var ct = TestContext.Current.CancellationToken;

        // Act
        var result = await service.Record(SubjectId, ContentCreditTestFields.Valid(), _ => true, Actor, ct);

        // Assert
        result.ShouldBeFailure(ResultStatus.Conflict, ResultErrorCodes.ConcurrencyConflict);
    }

    [Fact]
    public async Task Approve_publish_and_withdraw_each_leave_an_audit_record_and_keep_it_after_withdrawal()
    {
        // Arrange
        var store = new MemoryContentCreditStore();
        store.AddSubject(SubjectId);
        var service = new ContentCreditReviewService(store, store, TimeProvider.System);
        var ct = TestContext.Current.CancellationToken;
        var step2 = await service.Record(SubjectId, ContentCreditTestFields.Valid(), null, Actor, ct);
        step2.ShouldBeSuccess();

        // Act
        var step3 = await service.Approve(SubjectId, _ => true, Actor, ct);
        step3.ShouldBeSuccess();
        var step4 = await service.Publish(SubjectId, _ => true, Actor, ct);
        step4.ShouldBeSuccess();
        var published = await store.ListPublished([SubjectId], ct);
        var withdrawn = await service.Withdraw(SubjectId, _ => true, Actor, ct);

        // Assert
        published.ContainsKey(SubjectId).ShouldBeTrue("the published credit is listed");
        var review = withdrawn.ShouldBeSuccess();
        review.Credit.Status.ShouldBe(ContentCreditStatus.Withdrawn);
        review.Audit.Select(record => record.Operation).ShouldBe(
            [ContentCreditOperation.Record, ContentCreditOperation.Approve, ContentCreditOperation.Publish, ContentCreditOperation.Withdraw]);
    }

    [Fact]
    public async Task A_transition_of_an_unrecorded_credit_is_not_found_and_a_stale_version_is_a_conflict()
    {
        // Arrange
        var store = new MemoryContentCreditStore();
        store.AddSubject(SubjectId);
        var service = new ContentCreditReviewService(store, store, TimeProvider.System);
        var ct = TestContext.Current.CancellationToken;

        // Act
        var unrecorded = await service.Approve(SubjectId, _ => true, Actor, ct);
        var read = await service.Get(SubjectId, ct);
        var step5 = await service.Record(SubjectId, ContentCreditTestFields.Valid(), null, Actor, ct);
        step5.ShouldBeSuccess();
        var stale = await service.Approve(SubjectId, _ => false, Actor, ct);
        var invalidState = await service.Publish(SubjectId, _ => true, Actor, ct);

        // Assert
        unrecorded.Status.ShouldBe(ResultStatus.NotFound);
        read.Status.ShouldBe(ResultStatus.NotFound);
        stale.ShouldBeFailure(ResultStatus.Conflict, ResultErrorCodes.ConcurrencyConflict);
        invalidState.ShouldBeFailure(ResultStatus.Conflict, "content_credit_not_approved");
    }

    [Fact]
    public async Task Get_returns_the_credit_with_its_audit_history()
    {
        // Arrange
        var store = new MemoryContentCreditStore();
        store.AddSubject(SubjectId);
        var service = new ContentCreditReviewService(store, store, TimeProvider.System);
        var ct = TestContext.Current.CancellationToken;
        var step6 = await service.Record(SubjectId, ContentCreditTestFields.Valid(), null, Actor, ct);
        step6.ShouldBeSuccess();

        // Act
        var review = await service.Get(SubjectId, ct);

        // Assert
        review.ShouldBeSuccess().Audit.ShouldHaveSingleItem();
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("admin ")]
    [InlineData("ad\nmin")]
    [InlineData("ad​min")]
    public void Audit_records_reject_an_actor_that_is_not_a_bounded_identifier(string actor)
    {
        // Act
        var record = ContentCreditAuditRecord.Create(SubjectId, ContentCreditOperation.Record, actor, DateTimeOffset.UnixEpoch);

        // Assert
        record.ShouldBeFailure(ResultStatus.Invalid, record.ErrorDetails!.Code);
    }

    [Fact]
    public void Audit_records_validate_the_subject_and_the_operation()
    {
        // Arrange
        Func<object?> withoutSubject = () => ContentCreditAuditRecord.Create(Guid.Empty, ContentCreditOperation.Record, Actor, DateTimeOffset.UnixEpoch);
        Func<object?> unknownOperation = () => ContentCreditAuditRecord.Create(SubjectId, (ContentCreditOperation)99, Actor, DateTimeOffset.UnixEpoch);

        // Act, Assert
        withoutSubject.ShouldThrow<ArgumentException>().ParamName.ShouldBe("subjectId");
        unknownOperation.ShouldThrow<ArgumentOutOfRangeException>().ParamName.ShouldBe("operation");
    }
}
