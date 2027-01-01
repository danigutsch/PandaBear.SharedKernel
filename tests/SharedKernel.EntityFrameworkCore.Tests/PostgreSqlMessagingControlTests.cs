using Microsoft.EntityFrameworkCore;
using SharedKernel.Messaging.IntegrationEvents.EntityFrameworkCore;

namespace SharedKernel.EntityFrameworkCore.Tests;

/// <summary>Verifies the bounded payload reader, outbox republish, and terminal purges over real relational mappings.</summary>
[Trait(TestTraitNames.ScopeName, "integration")]
[Trait(TestTraitNames.CategoryName, IntegrationTestTraitValues.DatabaseIntegrationCategory)]
[Trait(TestTraitNames.CapabilityName, TestTraitValues.IntegrationEventTransport)]
public sealed class PostgreSqlMessagingControlTests(PostgreSqlFixture fixture)
{
    private const string Consumer = MessagingControlTestValues.Consumer;
    private static readonly DateTimeOffset RecordedAt = MessagingControlTestValues.RecordedAt;
    private static readonly DateTimeOffset ScheduledAt = MessagingControlTestValues.ScheduledAt;

    [Fact]
    public async Task Payload_reader_bounds_the_body_in_the_database_and_counts_characters()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await using var scenario = await PostgreSqlMessagingHealthScenario.Create(fixture, ct);
        var workflowId = Guid.CreateVersion7();
        var outbox = await scenario.SeedOutboxPayload("\"é€😀\"", RecordedAt, ct,
            row => row.MarkPublished(ScheduledAt), workflowId);

        // Act
        var tooLarge = await scenario.Run(async context => await IntegrationEventPayloadReader.ReadOutbox(context, outbox.EventId, 4, ct));
        var command = scenario.ReadCommands.ShouldHaveSingleItem();
        var found = await scenario.Run(async context => await IntegrationEventPayloadReader.ReadOutbox(context, outbox.EventId, 5, ct));

        // Assert
        tooLarge.Status.ShouldBe(IntegrationEventPayloadReadStatus.TooLarge);
        tooLarge.Payload.ShouldBeNull();
        tooLarge.Metadata.ShouldNotBeNull().PayloadLength.ShouldBe(5);
        found.Status.ShouldBe(IntegrationEventPayloadReadStatus.Found);
        found.Payload.ShouldBe("\"é€😀\"");
        var metadata = found.Metadata.ShouldNotBeNull();
        metadata.StorageId.ShouldBe(outbox.Id);
        metadata.WorkflowCorrelationId.ShouldBe(workflowId);
        metadata.RecordedAt.ShouldBe(RecordedAt);
        command.ShouldContain("health_outbox.operations_outbox", StringComparison.Ordinal);
        command.ShouldContain("length(", StringComparison.OrdinalIgnoreCase);
        command.ShouldContain("LIMIT", StringComparison.OrdinalIgnoreCase);
        command.ShouldNotContain("LastPublishError", StringComparison.Ordinal);
        command.ShouldNotContain("ExtensionAttributesJson", StringComparison.Ordinal);
        command.ShouldNotContain("Subject", StringComparison.Ordinal);
        command.ShouldNotContain("ClaimedBy", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Transport_payload_reader_reads_unprocessed_rows_for_the_exact_consumer_only()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await using var scenario = await PostgreSqlMessagingHealthScenario.Create(fixture, ct);
        await scenario.SeedTransport(Consumer, RecordedAt, ct,
            row => row.MarkPoisoned(RecordedAt, "private-error"), "poisoned-event", payload: "[1,2]");
        await scenario.SeedTransport(Consumer, RecordedAt, ct,
            row => row.MarkProcessed(ScheduledAt), "processed-event");
        await scenario.SeedTransport(MessagingControlTestValues.OtherConsumer, RecordedAt, ct, eventId: "foreign-event");

        // Act
        var poisoned = await scenario.Run(async context =>
            await IntegrationEventPayloadReader.ReadTransport(context, Consumer, "poisoned-event", 5, ct));
        var command = scenario.ReadCommands.ShouldHaveSingleItem();
        var tooLarge = await scenario.Run(async context =>
            await IntegrationEventPayloadReader.ReadTransport(context, Consumer, "poisoned-event", 4, ct));
        var processed = await scenario.Run(async context =>
            await IntegrationEventPayloadReader.ReadTransport(context, Consumer, "processed-event", 100, ct));
        var foreign = await scenario.Run(async context =>
            await IntegrationEventPayloadReader.ReadTransport(context, Consumer, "foreign-event", 100, ct));
        var absentOutbox = await scenario.Run(async context =>
            await IntegrationEventPayloadReader.ReadOutbox(context, "poisoned-event", 100, ct));

        // Assert
        poisoned.Status.ShouldBe(IntegrationEventPayloadReadStatus.Found);
        poisoned.Payload.ShouldBe("[1,2]");
        poisoned.Metadata.ShouldNotBeNull().EventId.ShouldBe("poisoned-event");
        poisoned.Metadata.PayloadLength.ShouldBe(5);
        tooLarge.Status.ShouldBe(IntegrationEventPayloadReadStatus.TooLarge);
        tooLarge.Payload.ShouldBeNull();
        processed.Status.ShouldBe(IntegrationEventPayloadReadStatus.NotFound);
        foreign.Status.ShouldBe(IntegrationEventPayloadReadStatus.NotFound);
        absentOutbox.Status.ShouldBe(IntegrationEventPayloadReadStatus.NotFound);
        command.ShouldContain("health_transport.operations_transport", StringComparison.Ordinal);
        command.ShouldContain("ConsumerName", StringComparison.Ordinal);
        command.ShouldContain("ProcessedAt", StringComparison.Ordinal);
        command.ShouldContain("length(", StringComparison.OrdinalIgnoreCase);
        command.ShouldNotContain("LastConsumeError", StringComparison.Ordinal);
        command.ShouldNotContain("ExtensionAttributesJson", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Republish_returns_a_published_row_to_the_pending_queue_once_and_leaves_claimed_rows()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await using var scenario = await PostgreSqlMessagingHealthScenario.Create(fixture, ct);
        var workflowId = Guid.CreateVersion7();
        var published = await scenario.SeedOutbox(RecordedAt, ct, row =>
        {
            row.MarkPublishFailed(RecordedAt, RecordedAt.AddSeconds(1), "private-error");
            row.MarkPublished(RecordedAt.AddMinutes(1));
        }, workflowId);
        var claimed = await scenario.SeedOutbox(RecordedAt.AddMinutes(1), ct, row => row.MarkClaimed("relay", ScheduledAt));

        // Act
        var first = await scenario.Run(async context => await IntegrationEventOutboxControl.ScheduleRepublish(
            context, published.EventId, ScheduledAt, ct));
        var second = await scenario.Run(async context => await IntegrationEventOutboxControl.ScheduleRepublish(
            context, published.EventId, ScheduledAt, ct));
        var secondCommands = scenario.ReadCommands.Count;
        var leased = await scenario.Run(async context => await IntegrationEventOutboxControl.ScheduleRepublish(
            context, claimed.EventId, ScheduledAt, ct));
        var absent = await scenario.Run(async context => await IntegrationEventOutboxControl.ScheduleRepublish(
            context, "absent-event", ScheduledAt, ct));
        var retained = await scenario.InspectRetainedOutbox(published.EventId, ct);
        var pending = await scenario.InspectOutbox(new(published.EventId, null, null), 10, null, ct);
        var claimedRow = await scenario.InspectRetainedOutbox(claimed.EventId, ct);

        // Assert
        first.ShouldBe(IntegrationEventRepublishOutcome.Republished);
        second.ShouldBe(IntegrationEventRepublishOutcome.AlreadyScheduled);
        secondCommands.ShouldBe(1);
        leased.ShouldBe(IntegrationEventRepublishOutcome.Claimed);
        absent.ShouldBe(IntegrationEventRepublishOutcome.NotFound);
        var row = retained.ShouldNotBeNull();
        row.StorageId.ShouldBe(published.Id);
        row.PublishedAt.ShouldBeNull();
        row.FailedAttempts.ShouldBe(0);
        row.NextAttemptAt.ShouldBe(ScheduledAt);
        row.WorkflowCorrelationId.ShouldBe(workflowId);
        var entry = pending.Entries.ShouldHaveSingleItem();
        entry.StorageId.ShouldBe(published.Id);
        entry.NextAttemptAt.ShouldBe(ScheduledAt);
        claimedRow.ShouldNotBeNull().NextAttemptAt.ShouldBeNull();
    }

    [Fact]
    public async Task Purges_delete_terminal_rows_only_and_repeat_as_not_found()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await using var scenario = await PostgreSqlMessagingHealthScenario.Create(fixture, ct);
        var pendingOutbox = await scenario.SeedOutbox(RecordedAt, ct);
        var publishedOutbox = await scenario.SeedOutbox(RecordedAt, ct, row => row.MarkPublished(ScheduledAt));
        await scenario.SeedTransport(Consumer, RecordedAt, ct,
            row => row.MarkPoisoned(RecordedAt, "private-error"), "poisoned-event");
        await scenario.SeedTransport(MessagingControlTestValues.OtherConsumer, RecordedAt, ct,
            row => row.MarkPoisoned(RecordedAt, "private-error"), "poisoned-event");
        await scenario.SeedTransport(Consumer, RecordedAt, ct,
            row => row.MarkConsumeFailed(RecordedAt, ScheduledAt, "private-error"), "retrying-event");

        // Act
        var outboxNotTerminal = await scenario.Run(async context =>
            await IntegrationEventOutboxControl.PurgePublished(context, pendingOutbox.EventId, ct));
        var outboxPurged = await scenario.Run(async context =>
            await IntegrationEventOutboxControl.PurgePublished(context, publishedOutbox.EventId, ct));
        var outboxRepeated = await scenario.Run(async context =>
            await IntegrationEventOutboxControl.PurgePublished(context, publishedOutbox.EventId, ct));
        var transportNotTerminal = await scenario.Run(async context =>
            await IntegrationEventTransportPoison.PurgePoisoned(context, Consumer, "retrying-event", ct));
        var transportPurged = await scenario.Run(async context =>
            await IntegrationEventTransportPoison.PurgePoisoned(context, Consumer, "poisoned-event", ct));
        var transportRepeated = await scenario.Run(async context =>
            await IntegrationEventTransportPoison.PurgePoisoned(context, Consumer, "poisoned-event", ct));
        var remainingTransport = await scenario.Run(async context => await context.Set<IntegrationEventTransportMessage>()
            .Select(row => new { row.ConsumerName, row.EventId }).ToListAsync(ct));
        var pendingRetained = await scenario.InspectRetainedOutbox(pendingOutbox.EventId, ct);
        var purgedRetained = await scenario.InspectRetainedOutbox(publishedOutbox.EventId, ct);

        // Assert
        outboxNotTerminal.ShouldBe(IntegrationEventPurgeOutcome.NotTerminal);
        outboxPurged.ShouldBe(IntegrationEventPurgeOutcome.Purged);
        outboxRepeated.ShouldBe(IntegrationEventPurgeOutcome.NotFound);
        transportNotTerminal.ShouldBe(IntegrationEventPurgeOutcome.NotTerminal);
        transportPurged.ShouldBe(IntegrationEventPurgeOutcome.Purged);
        transportRepeated.ShouldBe(IntegrationEventPurgeOutcome.NotFound);
        pendingRetained.ShouldNotBeNull();
        purgedRetained.ShouldBeNull();
        remainingTransport.Count.ShouldBe(2);
        remainingTransport.ShouldContain(row => row.ConsumerName == Consumer && row.EventId == "retrying-event");
        remainingTransport.ShouldContain(row => row.ConsumerName == MessagingControlTestValues.OtherConsumer
            && row.EventId == "poisoned-event");
    }

    [Fact]
    public async Task Republish_waits_for_the_retained_transport_delivery_to_be_purged_before_the_relay_publishes_again()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await using var scenario = await ContextQualifiedMessagingPostgreSqlScenario.Create(fixture, ct);
        var eventId = await scenario.EnqueueFirstOutbox(workflowCorrelationId: null, ct);
        var firstPublish = await scenario.PublishFirstOutbox(ct);
        var consumer = ContextQualifiedMessagingPostgreSqlScenario.FirstConsumer;

        // Act
        var retained = await scenario.RunFirst(async context =>
            await IntegrationEventOutboxControl.ScheduleRepublish(context, eventId, RecordedAt, ct));
        await scenario.PoisonFirstTransport(eventId, RecordedAt, ct);
        var purged = await scenario.RunFirst(async context =>
            await IntegrationEventTransportPoison.PurgePoisoned(context, consumer, eventId, ct));
        var republished = await scenario.RunFirst(async context =>
            await IntegrationEventOutboxControl.ScheduleRepublish(context, eventId, RecordedAt, ct));
        var secondPublish = await scenario.PublishFirstOutbox(ct);
        var transportCount = await scenario.CountFirstTransportMessages(ct);
        var delivery = await scenario.RunFirst(async context =>
            await IntegrationEventDeliveryInspection.ReadRetainedOutbox(context, eventId, ct));
        var redelivered = await scenario.RunFirst(async context =>
            await IntegrationEventPayloadReader.ReadTransport(context, consumer, eventId, 100, ct));

        // Assert
        firstPublish.ShouldBe(1);
        retained.ShouldBe(IntegrationEventRepublishOutcome.DeliveryRetained);
        purged.ShouldBe(IntegrationEventPurgeOutcome.Purged);
        republished.ShouldBe(IntegrationEventRepublishOutcome.Republished);
        secondPublish.ShouldBe(1);
        transportCount.ShouldBe(1);
        delivery.ShouldNotBeNull().PublishedAt.ShouldNotBeNull();
        redelivered.Status.ShouldBe(IntegrationEventPayloadReadStatus.Found);
    }
}
