using SharedKernel.Messaging.IntegrationEvents;
using SharedKernel.Testing.Messaging;

namespace SharedKernel.Testing.Tests;

/// <summary>Tests the shared capturing integration-event outbox.</summary>
[TestScope(TestScope.Unit)]
public sealed class CapturingIntegrationEventOutboxTests
{
    [Fact]
    public async Task Enqueue_records_events_in_order_without_a_workflow()
    {
        // Arrange
        var outbox = new CapturingIntegrationEventOutbox();
        var first = TourOpenedIntegrationEvent.Create("Andes");
        var second = TourOpenedIntegrationEvent.Create("Patagonia");

        // Act
        await outbox.Enqueue(first, TestContext.Current.CancellationToken);
        await outbox.Enqueue(second, TestContext.Current.CancellationToken);

        // Assert
        outbox.Enqueued.ShouldMatchCollection(
            enqueued => enqueued.ShouldBe(new EnqueuedIntegrationEvent(first, WorkflowCorrelationId: null)),
            enqueued => enqueued.ShouldBe(new EnqueuedIntegrationEvent(second, WorkflowCorrelationId: null)));
    }

    [Fact]
    public async Task Enqueue_records_the_workflow_correlation_identifier()
    {
        // Arrange
        var outbox = new CapturingIntegrationEventOutbox();
        var integrationEvent = TourOpenedIntegrationEvent.Create("Andes");
        var workflowId = Guid.CreateVersion7();

        // Act
        await outbox.Enqueue(integrationEvent, workflowId, TestContext.Current.CancellationToken);

        // Assert
        outbox.Enqueued.ShouldHaveSingleItem().ShouldBe(new EnqueuedIntegrationEvent(integrationEvent, workflowId));
    }

    [Fact]
    public async Task Enqueue_rejects_an_empty_workflow_correlation_identifier_like_the_durable_outbox()
    {
        // Arrange
        var outbox = new CapturingIntegrationEventOutbox();

        // Act
        Func<Task> enqueue = async () => await outbox.Enqueue(
            TourOpenedIntegrationEvent.Create("Andes"), Guid.Empty, TestContext.Current.CancellationToken);

        // Assert
        _ = await enqueue.ShouldThrow<ArgumentException>();
        outbox.Enqueued.ShouldBeEmpty();
    }

    [Fact]
    public async Task Enqueue_observes_cancellation_and_records_nothing()
    {
        // Arrange
        var outbox = new CapturingIntegrationEventOutbox();
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();

        // Act
        Func<Task> enqueue = async () => await outbox.Enqueue(TourOpenedIntegrationEvent.Create("Andes"), cancellation.Token);

        // Assert
        _ = await enqueue.ShouldThrow<OperationCanceledException>();
        outbox.Enqueued.ShouldBeEmpty();
    }

    [Fact]
    public async Task Enqueue_notifies_the_observer_when_the_event_is_enqueued()
    {
        // Arrange
        List<int> savesAtEnqueue = [];
        var saves = 0;
        var outbox = new CapturingIntegrationEventOutbox
        {
            OnEnqueue = _ => savesAtEnqueue.Add(saves),
        };

        // Act
        await outbox.Enqueue(TourOpenedIntegrationEvent.Create("Andes"), TestContext.Current.CancellationToken);
        saves++;
        await outbox.Enqueue(TourOpenedIntegrationEvent.Create("Patagonia"), TestContext.Current.CancellationToken);

        // Assert
        savesAtEnqueue.ShouldBeEquivalentTo(0, 1);
    }

    [Fact]
    public async Task Domain_event_outbox_enqueue_records_into_the_same_list()
    {
        // Arrange
        var outbox = new CapturingIntegrationEventOutbox();
        var integrationEvent = TourOpenedIntegrationEvent.Create("Andes");

        // Act
        await ((IDomainEventIntegrationEventOutbox)outbox).Enqueue(integrationEvent, TestContext.Current.CancellationToken);

        // Assert
        outbox.Enqueued.ShouldHaveSingleItem().IntegrationEvent.ShouldBeSameAs(integrationEvent);
    }
}
