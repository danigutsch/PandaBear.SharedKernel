namespace SharedKernel.EventSourcing.Tests.Unit;

/// <summary>Tests replaying, adding and clearing events on an event-sourced aggregate root.</summary>
public sealed class EventSourcedAggregateRootTests
{
    [Fact]
    public void Replay_applies_events_without_tracking_uncommitted_events()
    {
        // Arrange
        var aggregate = new TestAggregate("tour-1");
        var events = new object[]
        {
            new NameChanged("Romantic Road"),
            new NameChanged("Rota Romantica")
        };

        // Act
        aggregate.Replay(events);

        // Assert
        aggregate.Name.ShouldBe("Rota Romantica");
        aggregate.Version.ShouldBe(2);
        aggregate.GetUncommittedEvents().ShouldBeEmpty();
    }

    [Fact]
    public void Replay_rejects_null_event_without_advancing_version()
    {
        // Arrange
        var aggregate = new TestAggregate("tour-1");
        var events = new object?[] { null }.Cast<object>();

        // Act, Assert
        ShouldAssertionExtensions.ShouldThrow<ArgumentNullException>((Action)(() => aggregate.Replay(events)));
        aggregate.Version.ShouldBe(0);
        aggregate.GetUncommittedEvents().ShouldBeEmpty();
    }

    [Fact]
    public void Replay_rejects_missing_events()
    {
        // Arrange
        var aggregate = new TestAggregate("tour-1");

        // Act
        var exception = ShouldAssertionExtensions.ShouldThrow<ArgumentNullException>((Action)(() => aggregate.Replay(null!)));

        // Assert
        exception.ParamName.ShouldBe("events");
    }

    [Fact]
    public void AddEvent_rejects_a_null_event_without_advancing_version()
    {
        // Arrange
        var aggregate = new TestAggregate("tour-1");

        // Act
        var exception = ShouldAssertionExtensions.ShouldThrow<ArgumentNullException>((Action)(() => aggregate.Add(null!)));

        // Assert
        exception.ParamName.ShouldBe("domainEvent");
        aggregate.Version.ShouldBe(0);
        aggregate.GetUncommittedEvents().ShouldBeEmpty();
    }

    [Fact]
    public void AddEvent_applies_and_tracks_uncommitted_event()
    {
        // Arrange
        var aggregate = new TestAggregate("tour-1");

        // Act
        aggregate.ChangeName("Rota Romantica");

        // Assert
        var uncommittedEvent = aggregate.GetUncommittedEvents().ShouldHaveSingleItem();
        uncommittedEvent.ShouldBeOfType<NameChanged>();
        aggregate.Name.ShouldBe("Rota Romantica");
        aggregate.Version.ShouldBe(1);
    }

    [Fact]
    public void ClearUncommittedEvents_removes_tracked_events_without_changing_version()
    {
        // Arrange
        var aggregate = new TestAggregate("tour-1");
        aggregate.ChangeName("Rota Romantica");

        // Act
        aggregate.ClearUncommittedEvents();

        // Assert
        aggregate.GetUncommittedEvents().ShouldBeEmpty();
        aggregate.Version.ShouldBe(1);
    }

}
