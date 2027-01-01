using SharedKernel.Messaging;
using SharedKernel.Messaging.IntegrationEvents.EntityFrameworkCore;

namespace SharedKernel.EntityFrameworkCore.Tests;

/// <summary>Tests the bounded payload reader, outbox republish, and terminal purges through EF Core mappings.</summary>
[Trait(TestTraitNames.ScopeName, "unit")]
[Trait(TestTraitNames.CategoryName, TestTraits.CoreBehaviorCategory)]
[Trait(TestTraitNames.CapabilityName, TestTraitValues.IntegrationEventTransport)]
public sealed class IntegrationEventMessagingControlTests
{
    private const string Consumer = MessagingControlTestValues.Consumer;
    private static readonly DateTimeOffset ScheduledAt = MessagingControlTestValues.ScheduledAt;

    [Fact]
    public async Task Outbox_payload_reader_returns_metadata_and_body_within_the_bound_including_after_publication()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await using var scenario = new InMemoryMessagingControlScenario();
        var workflowId = Guid.CreateVersion7();
        var message = await scenario.SeedOutbox("{\"a\":1}", ct,
            row => row.MarkPublished(ScheduledAt), workflowId);

        // Act
        var read = await scenario.Run(async context => await IntegrationEventPayloadReader.ReadOutbox(context, message.EventId, 7, ct));

        // Assert
        read.Status.ShouldBe(IntegrationEventPayloadReadStatus.Found);
        read.Payload.ShouldBe("{\"a\":1}");
        var metadata = read.Metadata.ShouldNotBeNull();
        metadata.StorageId.ShouldBe(message.Id);
        metadata.EventId.ShouldBe(message.EventId);
        metadata.EventType.ShouldBe(message.EventType);
        metadata.WorkflowCorrelationId.ShouldBe(workflowId);
        metadata.RecordedAt.ShouldBe(MessagingControlTestValues.RecordedAt);
        metadata.DataContentType.ShouldBe("application/json");
        metadata.PayloadEncoding.ShouldBe(EventPayloadEncoding.Json);
        metadata.PayloadLength.ShouldBe(7);
    }

    [Fact]
    public async Task Payload_reader_returns_a_typed_too_large_result_without_the_body()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await using var scenario = new InMemoryMessagingControlScenario();
        var outbox = await scenario.SeedOutbox(new string('o', 11), ct);
        await scenario.SeedTransport(Consumer, "too-large-transport", new string('t', 11), ct);

        // Act
        var outboxRead = await scenario.Run(async context => await IntegrationEventPayloadReader.ReadOutbox(context, outbox.EventId, 10, ct));
        var transportRead = await scenario.Run(async context =>
            await IntegrationEventPayloadReader.ReadTransport(context, Consumer, "too-large-transport", 10, ct));
        var exactRead = await scenario.Run(async context => await IntegrationEventPayloadReader.ReadOutbox(context, outbox.EventId, 11, ct));

        // Assert
        outboxRead.Status.ShouldBe(IntegrationEventPayloadReadStatus.TooLarge);
        outboxRead.Payload.ShouldBeNull();
        outboxRead.Metadata.ShouldNotBeNull().PayloadLength.ShouldBe(11);
        transportRead.Status.ShouldBe(IntegrationEventPayloadReadStatus.TooLarge);
        transportRead.Payload.ShouldBeNull();
        transportRead.Metadata.ShouldNotBeNull().PayloadLength.ShouldBe(11);
        exactRead.Status.ShouldBe(IntegrationEventPayloadReadStatus.Found);
        exactRead.Payload.ShouldBe(new string('o', 11));
    }

    [Fact]
    public async Task Payload_reader_returns_not_found_for_absent_processed_or_other_consumer_rows()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await using var scenario = new InMemoryMessagingControlScenario();
        await scenario.SeedTransport(Consumer, "processed-event", "{}", ct, row => row.MarkProcessed(ScheduledAt));
        await scenario.SeedTransport(MessagingControlTestValues.OtherConsumer, "foreign-event", "{}", ct);

        // Act
        var outbox = await scenario.Run(async context => await IntegrationEventPayloadReader.ReadOutbox(context, "absent-event", 10, ct));
        var absent = await scenario.Run(async context =>
            await IntegrationEventPayloadReader.ReadTransport(context, Consumer, "absent-event", 10, ct));
        var processed = await scenario.Run(async context =>
            await IntegrationEventPayloadReader.ReadTransport(context, Consumer, "processed-event", 10, ct));
        var foreign = await scenario.Run(async context =>
            await IntegrationEventPayloadReader.ReadTransport(context, Consumer, "foreign-event", 10, ct));

        // Assert
        foreach (var read in new[] { outbox, absent, processed, foreign })
        {
            read.Status.ShouldBe(IntegrationEventPayloadReadStatus.NotFound);
            read.Metadata.ShouldBeNull();
            read.Payload.ShouldBeNull();
        }
    }

    [Fact]
    public async Task Transport_payload_reader_reads_a_poisoned_row_and_a_row_without_a_payload()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await using var scenario = new InMemoryMessagingControlScenario();
        var poisoned = await scenario.SeedTransport(Consumer, "poisoned-event", "[1]", ct,
            row => row.MarkPoisoned(MessagingControlTestValues.RecordedAt, "private-error"));
        await scenario.SeedTransport(Consumer, "empty-event", null, ct);

        // Act
        var read = await scenario.Run(async context =>
            await IntegrationEventPayloadReader.ReadTransport(context, Consumer, "poisoned-event", 3, ct));
        var empty = await scenario.Run(async context =>
            await IntegrationEventPayloadReader.ReadTransport(context, Consumer, "empty-event", 0, ct));

        // Assert
        read.Status.ShouldBe(IntegrationEventPayloadReadStatus.Found);
        read.Payload.ShouldBe("[1]");
        var metadata = read.Metadata.ShouldNotBeNull();
        metadata.StorageId.ShouldBe(poisoned.Id);
        metadata.EventId.ShouldBe("poisoned-event");
        metadata.PayloadLength.ShouldBe(3);
        empty.Status.ShouldBe(IntegrationEventPayloadReadStatus.Found);
        empty.Payload.ShouldBeNull();
        empty.Metadata.ShouldNotBeNull().PayloadLength.ShouldBeNull();
    }

    [Fact]
    public async Task Payload_reader_rejects_a_negative_bound_and_blank_identities()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await using var scenario = new InMemoryMessagingControlScenario();

        // Act
        var negative = await scenario.RunThrows<ArgumentOutOfRangeException>(async context =>
            await IntegrationEventPayloadReader.ReadOutbox(context, "event", -1, ct));
        var negativeTransport = await scenario.RunThrows<ArgumentOutOfRangeException>(async context =>
            await IntegrationEventPayloadReader.ReadTransport(context, Consumer, "event", -1, ct));
        var blankEvent = await scenario.RunThrows<ArgumentException>(async context =>
            await IntegrationEventPayloadReader.ReadOutbox(context, " ", 1, ct));
        var blankConsumer = await scenario.RunThrows<ArgumentException>(async context =>
            await IntegrationEventPayloadReader.ReadTransport(context, " ", "event", 1, ct));
        var nullContext = await scenario.RunThrows<ArgumentNullException>(async _ =>
            await IntegrationEventPayloadReader.ReadOutbox(null!, "event", 1, ct));

        // Assert
        negative.ParamName.ShouldBe("maxPayloadLength");
        negativeTransport.ParamName.ShouldBe("maxPayloadLength");
        blankEvent.ParamName.ShouldBe("eventId");
        blankConsumer.ParamName.ShouldBe("consumerName");
        nullContext.ParamName.ShouldBe("dbContext");
    }

    [Fact]
    public async Task Schedule_republish_returns_a_published_row_to_pending_under_the_same_event_ID_once()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await using var scenario = new InMemoryMessagingControlScenario();
        var message = await scenario.SeedOutbox("{}", ct, row =>
        {
            row.MarkPublishFailed(MessagingControlTestValues.RecordedAt, ScheduledAt, "private-error");
            row.MarkPublished(ScheduledAt);
        });
        var at = ScheduledAt.AddMinutes(5).ToOffset(TimeSpan.FromHours(2));

        // Act
        var first = await scenario.Run(async context => await IntegrationEventOutboxControl.ScheduleRepublish(context, message.EventId, at, ct));
        var second = await scenario.Run(async context => await IntegrationEventOutboxControl.ScheduleRepublish(context, message.EventId, at, ct));
        var stored = await scenario.FindOutbox(message.EventId, ct);

        // Assert
        first.ShouldBe(IntegrationEventRepublishOutcome.Republished);
        second.ShouldBe(IntegrationEventRepublishOutcome.AlreadyScheduled);
        var row = stored.ShouldNotBeNull();
        row.Id.ShouldBe(message.Id);
        row.PublishedAt.ShouldBeNull();
        row.NextPublishAttemptAt.ShouldBe(at);
        row.NextPublishAttemptAt!.Value.Offset.ShouldBe(TimeSpan.Zero);
        row.PublishAttempts.ShouldBe(0);
        row.LastPublishError.ShouldBeNull();
        row.ClaimedBy.ShouldBeNull();
    }

    [Fact]
    public async Task Schedule_republish_reschedules_only_an_unclaimed_pending_row()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await using var scenario = new InMemoryMessagingControlScenario();
        var retrying = await scenario.SeedOutbox("{}", ct,
            row => row.MarkPublishFailed(MessagingControlTestValues.RecordedAt, ScheduledAt.AddDays(1), "private-error"));
        var claimed = await scenario.SeedOutbox("{}", ct, row => row.MarkClaimed("relay", ScheduledAt));

        // Act
        var rescheduled = await scenario.Run(async context =>
            await IntegrationEventOutboxControl.ScheduleRepublish(context, retrying.EventId, ScheduledAt, ct));
        var leased = await scenario.Run(async context =>
            await IntegrationEventOutboxControl.ScheduleRepublish(context, claimed.EventId, ScheduledAt, ct));
        var absent = await scenario.Run(async context =>
            await IntegrationEventOutboxControl.ScheduleRepublish(context, "absent-event", ScheduledAt, ct));
        var retryRow = await scenario.FindOutbox(retrying.EventId, ct);
        var claimedRow = await scenario.FindOutbox(claimed.EventId, ct);

        // Assert
        rescheduled.ShouldBe(IntegrationEventRepublishOutcome.Rescheduled);
        leased.ShouldBe(IntegrationEventRepublishOutcome.Claimed);
        absent.ShouldBe(IntegrationEventRepublishOutcome.NotFound);
        var retry = retryRow.ShouldNotBeNull();
        retry.NextPublishAttemptAt.ShouldBe(ScheduledAt);
        retry.PublishAttempts.ShouldBe(1);
        retry.LastPublishError.ShouldBe("private-error");
        var stillClaimed = claimedRow.ShouldNotBeNull();
        stillClaimed.NextPublishAttemptAt.ShouldBeNull();
        stillClaimed.ClaimedBy.ShouldBe("relay");
    }

    [Fact]
    public async Task Purge_published_removes_only_a_terminal_outbox_row_and_repeats_as_not_found()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await using var scenario = new InMemoryMessagingControlScenario();
        var pending = await scenario.SeedOutbox("{}", ct);
        var published = await scenario.SeedOutbox("{}", ct, row => row.MarkPublished(ScheduledAt));

        // Act
        var notTerminal = await scenario.Run(async context => await IntegrationEventOutboxControl.PurgePublished(context, pending.EventId, ct));
        var purged = await scenario.Run(async context => await IntegrationEventOutboxControl.PurgePublished(context, published.EventId, ct));
        var repeated = await scenario.Run(async context => await IntegrationEventOutboxControl.PurgePublished(context, published.EventId, ct));
        var pendingRow = await scenario.FindOutbox(pending.EventId, ct);
        var purgedRow = await scenario.FindOutbox(published.EventId, ct);

        // Assert
        notTerminal.ShouldBe(IntegrationEventPurgeOutcome.NotTerminal);
        purged.ShouldBe(IntegrationEventPurgeOutcome.Purged);
        repeated.ShouldBe(IntegrationEventPurgeOutcome.NotFound);
        pendingRow.ShouldNotBeNull();
        purgedRow.ShouldBeNull();
    }

    [Fact]
    public async Task Purge_poisoned_removes_only_the_selected_consumers_terminal_row_and_repeats_as_not_found()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await using var scenario = new InMemoryMessagingControlScenario();
        await scenario.SeedTransport(Consumer, "poisoned-event", "{}", ct,
            row => row.MarkPoisoned(MessagingControlTestValues.RecordedAt, "private-error"));
        await scenario.SeedTransport(MessagingControlTestValues.OtherConsumer, "poisoned-event", "{}", ct,
            row => row.MarkPoisoned(MessagingControlTestValues.RecordedAt, "private-error"));
        await scenario.SeedTransport(Consumer, "retrying-event", "{}", ct,
            row => row.MarkConsumeFailed(MessagingControlTestValues.RecordedAt, ScheduledAt, "private-error"));

        // Act
        var notTerminal = await scenario.Run(async context =>
            await IntegrationEventTransportPoison.PurgePoisoned(context, Consumer, "retrying-event", ct));
        var purged = await scenario.Run(async context =>
            await IntegrationEventTransportPoison.PurgePoisoned(context, Consumer, "poisoned-event", ct));
        var repeated = await scenario.Run(async context =>
            await IntegrationEventTransportPoison.PurgePoisoned(context, Consumer, "poisoned-event", ct));
        var retryingRows = await scenario.CountTransport("retrying-event", ct);
        var poisonedRows = await scenario.CountTransport("poisoned-event", ct);
        var otherPoisoned = await scenario.Run(async context =>
            await IntegrationEventTransportPoison.CountPoisoned(context, MessagingControlTestValues.OtherConsumer, ct));

        // Assert
        notTerminal.ShouldBe(IntegrationEventPurgeOutcome.NotTerminal);
        purged.ShouldBe(IntegrationEventPurgeOutcome.Purged);
        repeated.ShouldBe(IntegrationEventPurgeOutcome.NotFound);
        retryingRows.ShouldBe(1);
        poisonedRows.ShouldBe(1);
        otherPoisoned.ShouldBe(1);
    }

    [Fact]
    public async Task Controls_reject_missing_contexts_and_blank_identities()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await using var scenario = new InMemoryMessagingControlScenario();

        // Act
        var republishContext = await scenario.RunThrows<ArgumentNullException>(async _ =>
            await IntegrationEventOutboxControl.ScheduleRepublish(null!, "event", ScheduledAt, ct));
        var republishEvent = await scenario.RunThrows<ArgumentException>(async context =>
            await IntegrationEventOutboxControl.ScheduleRepublish(context, " ", ScheduledAt, ct));
        var purgeContext = await scenario.RunThrows<ArgumentNullException>(async _ =>
            await IntegrationEventOutboxControl.PurgePublished(null!, "event", ct));
        var purgeEvent = await scenario.RunThrows<ArgumentException>(async context =>
            await IntegrationEventOutboxControl.PurgePublished(context, "", ct));
        var poisonContext = await scenario.RunThrows<ArgumentNullException>(async _ =>
            await IntegrationEventTransportPoison.PurgePoisoned(null!, Consumer, "event", ct));
        var poisonConsumer = await scenario.RunThrows<ArgumentException>(async context =>
            await IntegrationEventTransportPoison.PurgePoisoned(context, " ", "event", ct));
        var poisonEvent = await scenario.RunThrows<ArgumentException>(async context =>
            await IntegrationEventTransportPoison.PurgePoisoned(context, Consumer, " ", ct));

        // Assert
        republishContext.ParamName.ShouldBe("dbContext");
        republishEvent.ParamName.ShouldBe("eventId");
        purgeContext.ParamName.ShouldBe("dbContext");
        purgeEvent.ParamName.ShouldBe("eventId");
        poisonContext.ParamName.ShouldBe("dbContext");
        poisonConsumer.ParamName.ShouldBe("consumerName");
        poisonEvent.ParamName.ShouldBe("eventId");
    }

    [Fact]
    public async Task Retained_outbox_delivery_carries_the_stored_workflow_correlation_ID()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await using var scenario = new InMemoryMessagingControlScenario();
        var workflowId = Guid.CreateVersion7();
        var correlated = await scenario.SeedOutbox("{}", ct, row => row.MarkPublished(ScheduledAt), workflowId);
        var uncorrelated = await scenario.SeedOutbox("{}", ct);

        // Act
        var published = await scenario.Run(async context =>
            await IntegrationEventDeliveryInspection.ReadRetainedOutbox(context, correlated.EventId, ct));
        var pending = await scenario.Run(async context =>
            await IntegrationEventDeliveryInspection.ReadRetainedOutbox(context, uncorrelated.EventId, ct));

        // Assert
        published.ShouldNotBeNull().WorkflowCorrelationId.ShouldBe(workflowId);
        published.PublishedAt.ShouldBe(ScheduledAt);
        pending.ShouldNotBeNull().WorkflowCorrelationId.ShouldBeNull();
    }

    [Fact]
    public async Task Schedule_republish_leaves_a_published_row_while_a_transport_delivery_is_retained()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await using var scenario = new InMemoryMessagingControlScenario();
        var message = await scenario.SeedOutbox("{}", ct, row => row.MarkPublished(ScheduledAt));
        await scenario.SeedTransport(MessagingControlTestValues.OtherConsumer, message.EventId, "{}", ct,
            row => row.MarkProcessed(ScheduledAt));

        // Act
        var outcome = await scenario.Run(async context =>
            await IntegrationEventOutboxControl.ScheduleRepublish(context, message.EventId, ScheduledAt.AddHours(1), ct));
        var stored = await scenario.FindOutbox(message.EventId, ct);

        // Assert
        outcome.ShouldBe(IntegrationEventRepublishOutcome.DeliveryRetained);
        var row = stored.ShouldNotBeNull();
        row.PublishedAt.ShouldBe(ScheduledAt);
        row.NextPublishAttemptAt.ShouldBeNull();
    }
}
