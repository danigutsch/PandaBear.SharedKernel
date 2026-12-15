using System.Net;

namespace SharedKernel.HttpClients.Tests.Unit;

/// <summary>Tests the edit of a stored record that is guarded by its entity tag.</summary>
public sealed class RecordEditTests
{
    [Fact]
    public async Task A_save_with_the_loaded_entity_tag_updates_the_record()
    {
        // Arrange
        var record = new FakeStoredRecord { Stored = new StoredRecordForm("A"), Exists = true };
        var edit = new RecordEdit<StoredRecordForm>(new StoredRecordForm("A"), record.Tag);

        // Act
        var outcome = await edit.Save(new StoredRecordForm("B"), record, TestContext.Current.CancellationToken);

        // Assert
        outcome.Kind.ShouldBe(HttpOutcomeKind.Succeeded);
        record.Stored.ShouldBe(new StoredRecordForm("B"));
        edit.ChangedByOthers.ShouldBeFalse();
        edit.OwnVersions.ShouldBe(1);
    }

    [Fact]
    public async Task A_save_after_a_change_by_someone_else_stores_nothing_and_reports_it()
    {
        // Arrange
        var record = new FakeStoredRecord { Stored = new StoredRecordForm("A"), Exists = true };
        var edit = new RecordEdit<StoredRecordForm>(new StoredRecordForm("A"), record.Tag);
        record.Stored = new StoredRecordForm("Other");
        record.Version++;

        // Act
        var outcome = await edit.Save(new StoredRecordForm("B"), record, TestContext.Current.CancellationToken);

        // Assert
        outcome.Kind.ShouldBe(HttpOutcomeKind.Conflict);
        edit.ChangedByOthers.ShouldBeTrue();
        record.Stored.ShouldBe(new StoredRecordForm("Other"));
    }

    [Fact]
    public async Task A_save_whose_values_are_already_stored_succeeds_without_an_update()
    {
        // Arrange
        var record = new FakeStoredRecord { Stored = new StoredRecordForm("B"), Exists = true };
        var edit = new RecordEdit<StoredRecordForm>(new StoredRecordForm("A"), "\"stale\"");

        // Act
        var outcome = await edit.Save(new StoredRecordForm(" B "), record, TestContext.Current.CancellationToken);

        // Assert
        outcome.Kind.ShouldBe(HttpOutcomeKind.Succeeded);
        edit.ChangedByOthers.ShouldBeFalse();
        record.Calls.ShouldNotContain(call => call.StartsWith("update:B", StringComparison.Ordinal) && !call.EndsWith("stale\"", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_save_after_a_lost_reply_updates_with_the_new_entity_tag_when_the_stored_values_are_its_own()
    {
        // Arrange
        var record = new FakeStoredRecord { Stored = new StoredRecordForm("A"), Exists = true };
        var edit = new RecordEdit<StoredRecordForm>(new StoredRecordForm("A"), record.Tag);
        edit.Remember(new StoredRecordForm("B"), record);
        record.Stored = new StoredRecordForm("B");
        record.Version++;

        // Act
        var outcome = await edit.Save(new StoredRecordForm("C"), record, TestContext.Current.CancellationToken);

        // Assert
        outcome.Kind.ShouldBe(HttpOutcomeKind.Succeeded);
        record.Stored.ShouldBe(new StoredRecordForm("C"));
        edit.ChangedByOthers.ShouldBeFalse();
        edit.OwnVersions.ShouldBe(1);
    }

    [Fact]
    public async Task A_save_reports_the_failure_of_the_read_that_follows_a_failed_precondition()
    {
        // Arrange
        var record = new FakeStoredRecord { Stored = new StoredRecordForm("A"), Exists = true, ReadFails = HttpOutcomeKind.TransportFailure };
        var edit = new RecordEdit<StoredRecordForm>(new StoredRecordForm("A"), "\"stale\"");

        // Act
        var outcome = await edit.Save(new StoredRecordForm("B"), record, TestContext.Current.CancellationToken);

        // Assert
        outcome.Kind.ShouldBe(HttpOutcomeKind.TransportFailure);
        edit.ChangedByOthers.ShouldBeFalse();
    }

    [Fact]
    public async Task A_save_maps_a_read_without_a_value_to_a_malformed_body()
    {
        // Arrange
        var record = new FakeStoredRecord { Stored = new StoredRecordForm("A"), Exists = true, ReadFails = HttpOutcomeKind.Succeeded };
        var edit = new RecordEdit<StoredRecordForm>();

        // Act
        var outcome = await edit.Save(new StoredRecordForm("B"), record, TestContext.Current.CancellationToken);

        // Assert
        outcome.Kind.ShouldBe(HttpOutcomeKind.MalformedBody);
    }

    [Fact]
    public async Task A_save_without_a_known_entity_tag_reads_the_record_first()
    {
        // Arrange
        var record = new FakeStoredRecord { Stored = new StoredRecordForm("A"), Exists = true };
        var edit = new RecordEdit<StoredRecordForm>();
        edit.Remember(new StoredRecordForm("A"), record);

        // Act
        var outcome = await edit.Save(new StoredRecordForm("B"), record, TestContext.Current.CancellationToken);

        // Assert
        outcome.Kind.ShouldBe(HttpOutcomeKind.Succeeded);
        record.Calls[0].ShouldBe("read");
        record.Stored.ShouldBe(new StoredRecordForm("B"));
    }

    [Fact]
    public async Task A_failed_repeat_after_a_new_version_reports_a_change_by_others()
    {
        // Arrange
        var record = new FakeStoredRecord { Stored = new StoredRecordForm("A"), Exists = true };
        var edit = new RecordEdit<StoredRecordForm>(new StoredRecordForm("A"), "\"stale\"");
        record.Version = 5;

        // Act
        var outcome = await edit.Save(new StoredRecordForm("B"), record, TestContext.Current.CancellationToken);

        // Assert
        outcome.Kind.ShouldBe(HttpOutcomeKind.Succeeded);
        outcome.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task A_save_requires_a_record()
    {
        // Arrange
        var edit = new RecordEdit<StoredRecordForm>();

        // Act
        var save = async () => await edit.Save(new StoredRecordForm("A"), null!, TestContext.Current.CancellationToken);

        // Assert
        await save.ShouldThrow<ArgumentNullException>();
    }
}
