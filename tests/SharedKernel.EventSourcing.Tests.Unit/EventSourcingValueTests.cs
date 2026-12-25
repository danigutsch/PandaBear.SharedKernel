namespace SharedKernel.EventSourcing.Tests.Unit;

/// <summary>Tests the stream id, stream revision, expected revision, envelope and checkpoint value types.</summary>
public sealed class EventSourcingValueTests
{
    [Fact]
    public void StreamId_from_trims_value()
    {
        // Arrange
        const string value = " catalog-tour-tour-1 ";

        // Act
        var streamId = StreamId.From(value);

        // Assert
        streamId.Value.ShouldBe("catalog-tour-tour-1");
        streamId.ToString().ShouldBe("catalog-tour-tour-1");
    }

    [Fact]
    public void StreamId_from_rejects_null_value()
    {
        // Arrange
        string? value = null;

        // Act, Assert
        ShouldAssertionExtensions.ShouldThrow<ArgumentNullException>((Func<object?>)(() => StreamId.From(value)));
    }

    [Fact]
    public void StreamId_default_instance_rejects_value_access()
    {
        // Arrange
        var streamId = default(StreamId);

        // Act
        var value = ShouldAssertionExtensions.ShouldThrow<InvalidOperationException>((Func<object?>)(() => streamId.Value));
        var text = ShouldAssertionExtensions.ShouldThrow<InvalidOperationException>((Func<object?>)(() => streamId.ToString()));

        // Assert
        value.Message.ShouldBe("StreamId must be created through StreamId.From before it can be used.");
        text.Message.ShouldBe(value.Message);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void StreamId_from_rejects_blank_values(string value)
    {
        // Act
        var exception = ShouldAssertionExtensions.ShouldThrow<ArgumentException>((Func<object?>)(() => StreamId.From(value)));

        // Assert
        exception.ParamName.ShouldBe("value");
        exception.Message.ShouldStartWith("Stream identifiers cannot be empty or whitespace.", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void StreamRevision_from_rejects_non_positive_values(long value)
    {
        // Act, Assert
        ShouldAssertionExtensions.ShouldThrow<ArgumentOutOfRangeException>((Func<object?>)(() => StreamRevision.From(value)));
    }

    [Fact]
    public void StreamRevision_default_instance_rejects_value_access()
    {
        // Arrange
        var revision = default(StreamRevision);

        // Act
        var exception = ShouldAssertionExtensions.ShouldThrow<InvalidOperationException>((Func<object?>)(() => revision.Value));

        // Assert
        exception.Message.ShouldBe("StreamRevision must be created through StreamRevision.From before it can be used.");
    }

    [Fact]
    public void A_revision_conflict_without_details_has_the_general_message()
    {
        // Act
        var exception = new ExpectedStreamRevisionConflictException();

        // Assert
        exception.Message.ShouldBe("Expected stream revision did not match the actual stream revision.");
        exception.ExpectedRevision.ShouldBe(ExpectedStreamRevision.Any);
        exception.ActualRevision.ShouldBeNull();
    }

    [Fact]
    public void A_revision_conflict_names_the_stream_and_both_revisions()
    {
        // Arrange
        var stream = StreamId.From("tour-1");
        var third = StreamRevision.From(3);
        var fifth = StreamRevision.From(5);

        // Act
        var specific = new ExpectedStreamRevisionConflictException(stream, ExpectedStreamRevision.From(third), fifth);
        var missing = new ExpectedStreamRevisionConflictException(stream, ExpectedStreamRevision.From(third), null);
        var existing = new ExpectedStreamRevisionConflictException(stream, ExpectedStreamRevision.NoStream, fifth);
        var any = new ExpectedStreamRevisionConflictException(stream, ExpectedStreamRevision.Any, fifth);

        // Assert
        specific.Message.ShouldBe("Stream 'tour-1' expected 3, but actual revision was 5.");
        missing.Message.ShouldBe("Stream 'tour-1' expected 3, but actual revision was no stream.");
        existing.Message.ShouldBe("Stream 'tour-1' expected no stream, but actual revision was 5.");
        any.Message.ShouldBe("Stream 'tour-1' expected any revision, but actual revision was 5.");
        specific.StreamId.ShouldBe(stream);
        specific.ExpectedRevision.ShouldBe(ExpectedStreamRevision.From(third));
        specific.ActualRevision.ShouldBe(fifth);
    }

    [Fact]
    public void ExpectedStreamRevision_from_represents_specific_revision()
    {
        // Arrange
        var revision = StreamRevision.From(3);

        // Act
        var expectedRevision = ExpectedStreamRevision.From(revision);

        // Assert
        expectedRevision.Value.ShouldBe(3);
        expectedRevision.RequiresEmptyStream.ShouldBeFalse();
    }

    [Fact]
    public void ExpectedStreamRevision_any_accepts_any_current_revision()
    {
        // Act
        var expectedRevision = ExpectedStreamRevision.Any;

        // Assert
        expectedRevision.Value.ShouldBeNull();
        expectedRevision.RequiresEmptyStream.ShouldBeFalse();
    }

    [Fact]
    public void ExpectedStreamRevision_nostream_requires_empty_stream()
    {
        // Act
        var expectedRevision = ExpectedStreamRevision.NoStream;

        // Assert
        expectedRevision.Value.ShouldBeNull();
        expectedRevision.RequiresEmptyStream.ShouldBeTrue();
    }

    [Fact]
    public void EventEnvelope_stores_stream_event_metadata()
    {
        // Arrange
        var streamId = StreamId.From("catalog-tour-tour-1");
        var revision = StreamRevision.From(4);
        var eventId = Guid.Parse("11111111-1111-1111-1111-111111111111");
        var data = new TourPublished("tour-1");
        var recordedAt = new DateTimeOffset(2026, 6, 21, 17, 30, 0, TimeSpan.Zero);

        // Act
        var envelope = new EventEnvelope(streamId, 12, revision, eventId, "TourPublished", data, recordedAt);

        // Assert
        envelope.StreamId.ShouldBe(streamId);
        envelope.Position.ShouldBe(12);
        envelope.Revision.ShouldBe(revision);
        envelope.EventId.ShouldBe(eventId);
        envelope.EventType.ShouldBe("TourPublished");
        envelope.Data.ShouldBe(data);
        envelope.RecordedAt.ShouldBe(recordedAt);
    }

    [Fact]
    public void ProjectionCheckpoint_stores_projection_position()
    {
        // Act
        var checkpoint = new ProjectionCheckpoint("catalog-tour-projection", 42);

        // Assert
        checkpoint.ProjectionName.ShouldBe("catalog-tour-projection");
        checkpoint.Position.ShouldBe(42);
    }

}
