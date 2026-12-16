namespace SharedKernel.HttpClients.Tests.Unit;

/// <summary>Tests that a create form sent again after a lost reply never reports later edits as saved.</summary>
public sealed class RepeatedCreateTests
{
    [Fact]
    public async Task A_first_submit_creates_the_record()
    {
        // Arrange
        var record = new FakeStoredRecord();
        var create = new RepeatedCreate<StoredRecordForm>();

        // Act
        var outcome = await create.Submit(new StoredRecordForm("A"), record, TestContext.Current.CancellationToken);

        // Assert
        outcome.Kind.ShouldBe(HttpOutcomeKind.Succeeded);
        create.Status.ShouldBe(RepeatedCreateStatus.None);
        create.HasEarlierVersion.ShouldBeFalse();
    }

    [Fact]
    public async Task A_repeat_of_the_same_values_succeeds_with_the_location_of_the_record()
    {
        // Arrange
        var record = new FakeStoredRecord { Exists = true, Stored = new StoredRecordForm("A") };
        var create = new RepeatedCreate<StoredRecordForm>();

        // Act
        var outcome = await create.Submit(new StoredRecordForm("A"), record, TestContext.Current.CancellationToken);

        // Assert
        outcome.Kind.ShouldBe(HttpOutcomeKind.Succeeded);
        outcome.Location.ShouldBe(new Uri("/records/1", UriKind.Relative));
        record.Calls.ShouldNotContain("read");
    }

    [Fact]
    public async Task A_repeat_with_other_values_after_a_lost_reply_saves_them_as_changes()
    {
        // Arrange
        var record = new FakeStoredRecord { Exists = true, Stored = new StoredRecordForm("A") };
        var create = new RepeatedCreate<StoredRecordForm>();
        var first = await create.Submit(new StoredRecordForm("A"), record, TestContext.Current.CancellationToken);
        first.Kind.ShouldBe(HttpOutcomeKind.Succeeded);

        // Act
        var outcome = await create.Submit(new StoredRecordForm("B"), record, TestContext.Current.CancellationToken);

        // Assert
        outcome.Kind.ShouldBe(HttpOutcomeKind.Conflict);
        create.Status.ShouldBe(RepeatedCreateStatus.ChangesNotSaved);
        create.HasEarlierVersion.ShouldBeTrue();
    }

    [Fact]
    public async Task A_submit_that_follows_a_changes_not_saved_status_updates_the_record()
    {
        // Arrange
        var record = new FakeStoredRecord();
        var create = new RepeatedCreate<StoredRecordForm>();
        await create.Submit(new StoredRecordForm("A"), record, TestContext.Current.CancellationToken);
        await create.Submit(new StoredRecordForm("B"), record, TestContext.Current.CancellationToken);
        create.Status.ShouldBe(RepeatedCreateStatus.ChangesNotSaved);
        create.HasEarlierVersion.ShouldBeTrue();

        // Act
        var outcome = await create.Submit(new StoredRecordForm("B"), record, TestContext.Current.CancellationToken);

        // Assert
        outcome.Kind.ShouldBe(HttpOutcomeKind.Succeeded);
        create.Status.ShouldBe(RepeatedCreateStatus.None);
        record.Stored.ShouldBe(new StoredRecordForm("B"));
    }

    [Fact]
    public async Task A_record_that_someone_else_changed_is_reported_and_not_overwritten()
    {
        // Arrange
        var record = new FakeStoredRecord { Exists = true, Stored = new StoredRecordForm("Other") };
        var create = new RepeatedCreate<StoredRecordForm>();
        await create.Submit(new StoredRecordForm("A"), record, TestContext.Current.CancellationToken);
        await create.Submit(new StoredRecordForm("B"), record, TestContext.Current.CancellationToken);

        // Act
        var outcome = await create.Submit(new StoredRecordForm("B"), record, TestContext.Current.CancellationToken);

        // Assert
        outcome.Kind.ShouldBe(HttpOutcomeKind.Conflict);
        outcome.Location.ShouldNotBeNull();
        create.Status.ShouldBe(RepeatedCreateStatus.ChangedByOthers);
        record.Stored.ShouldBe(new StoredRecordForm("Other"));
    }

    [Fact]
    public async Task A_record_that_the_API_cannot_update_never_reports_a_change_by_others_for_its_own_values()
    {
        // Arrange
        var inner = new FakeStoredRecord { Exists = true, Stored = new StoredRecordForm("A") };
        var record = new FakeCreatedOnlyRecord(inner);
        var create = new RepeatedCreate<StoredRecordForm>();
        await create.Submit(new StoredRecordForm("A"), record, TestContext.Current.CancellationToken);

        // Act
        var outcome = await create.Submit(new StoredRecordForm("B"), record, TestContext.Current.CancellationToken);

        // Assert
        outcome.Kind.ShouldBe(HttpOutcomeKind.Conflict);
        create.Status.ShouldBe(RepeatedCreateStatus.ChangesNotSaved);
    }

    [Fact]
    public async Task A_repeat_whose_stored_version_cannot_be_read_keeps_the_conflict_and_does_not_report_saved()
    {
        // Arrange
        var record = new FakeStoredRecord { Exists = true, Stored = new StoredRecordForm("A"), ReadFails = HttpOutcomeKind.TransportFailure };
        var create = new RepeatedCreate<StoredRecordForm>();
        await create.Submit(new StoredRecordForm("A"), record, TestContext.Current.CancellationToken);

        // Act
        var outcome = await create.Submit(new StoredRecordForm("B"), new FakeCreatedOnlyRecord(record), TestContext.Current.CancellationToken);

        // Assert
        outcome.Kind.ShouldBe(HttpOutcomeKind.Conflict);
        create.Status.ShouldBe(RepeatedCreateStatus.ChangesNotSaved);
    }

    [Fact]
    public async Task A_repeat_with_values_that_the_API_stored_in_an_earlier_attempt_succeeds()
    {
        // Arrange
        var record = new FakeStoredRecord { Exists = true, Stored = new StoredRecordForm("A") };
        var create = new RepeatedCreate<StoredRecordForm>();
        await create.Submit(new StoredRecordForm("A"), new FakeCreatedOnlyRecord(record), TestContext.Current.CancellationToken);
        await create.Submit(new StoredRecordForm("B"), new FakeCreatedOnlyRecord(record), TestContext.Current.CancellationToken);
        record.Stored = new StoredRecordForm("B");

        // Act
        var outcome = await create.Submit(new StoredRecordForm("B"), new FakeCreatedOnlyRecord(record), TestContext.Current.CancellationToken);

        // Assert
        outcome.Kind.ShouldBe(HttpOutcomeKind.Succeeded);
        create.Status.ShouldBe(RepeatedCreateStatus.None);
    }

    [Fact]
    public async Task A_submit_requires_a_record()
    {
        // Arrange
        var create = new RepeatedCreate<StoredRecordForm>();

        // Act
        var submit = async () => await create.Submit(new StoredRecordForm("A"), null!, TestContext.Current.CancellationToken);

        // Assert
        await submit.ShouldThrow<ArgumentNullException>();
    }
}
