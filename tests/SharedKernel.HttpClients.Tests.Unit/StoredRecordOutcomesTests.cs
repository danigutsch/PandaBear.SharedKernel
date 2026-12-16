using System.Net;

namespace SharedKernel.HttpClients.Tests.Unit;

/// <summary>Tests how the outcomes of a stored record are read.</summary>
public sealed class StoredRecordOutcomesTests
{
    [Fact]
    public void Only_a_conflict_with_a_location_means_that_the_record_already_exists()
    {
        // Arrange
        var repeated = HttpOutcomeMapper.Status(HttpOutcomeKind.Conflict, HttpStatusCode.Conflict) with { Location = new Uri("/r/1", UriKind.Relative) };
        var other = HttpOutcomeMapper.Status(HttpOutcomeKind.Conflict, HttpStatusCode.Conflict);

        // Act
        var results = (repeated.AlreadyExisted(), other.AlreadyExisted());

        // Assert
        results.ShouldBe((true, false));
    }

    [Fact]
    public void Find_keeps_the_entity_tag_of_a_read_that_contains_the_record()
    {
        // Arrange
        var read = HttpOutcomeMapper.Succeeded(HttpStatusCode.OK, "stored") with { ETag = "\"7\"" };

        // Act
        var outcome = read.Find(value => new StoredRecordForm(value));

        // Assert
        outcome.Kind.ShouldBe(HttpOutcomeKind.Succeeded);
        outcome.Value.ShouldBe(new StoredRecordForm("stored"));
        outcome.ETag.ShouldBe("\"7\"");
    }

    [Fact]
    public void Find_reports_not_found_when_the_read_does_not_contain_the_record()
    {
        // Arrange
        var read = HttpOutcomeMapper.Succeeded(HttpStatusCode.OK, "stored");

        // Act
        var outcome = read.Find<string, StoredRecordForm>(_ => null);

        // Assert
        outcome.Kind.ShouldBe(HttpOutcomeKind.NotFound);
    }

    [Fact]
    public void Find_keeps_the_kind_and_status_of_a_failed_read()
    {
        // Arrange
        var read = HttpOutcomeMapper.Status<string>(HttpOutcomeKind.Forbidden, HttpStatusCode.Forbidden);

        // Act
        var outcome = read.Find(value => new StoredRecordForm(value));

        // Assert
        outcome.Kind.ShouldBe(HttpOutcomeKind.Forbidden);
        outcome.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }
}
