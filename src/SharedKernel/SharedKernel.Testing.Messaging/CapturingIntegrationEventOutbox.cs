using SharedKernel.Messaging.IntegrationEvents;

namespace SharedKernel.Testing.Messaging;

/// <summary>
/// Integration-event outbox that records enqueued events in memory instead of storing them, for application tests.
/// It serves both <see cref="IIntegrationEventOutbox" /> and <see cref="IDomainEventIntegrationEventOutbox" />.
/// </summary>
public sealed class CapturingIntegrationEventOutbox : IIntegrationEventOutbox, IDomainEventIntegrationEventOutbox
{
    private readonly List<EnqueuedIntegrationEvent> enqueued = [];
    private readonly Lock gate = new();

    /// <summary>
    /// Gets the enqueued events in enqueue order.
    /// </summary>
    public IReadOnlyList<EnqueuedIntegrationEvent> Enqueued
    {
        get
        {
            lock (gate)
            {
                return [.. enqueued];
            }
        }
    }

    /// <summary>
    /// Gets an observer called with each event as it is enqueued, after it is recorded, for example to note the state of a
    /// unit of work at that moment.
    /// </summary>
    public Action<EnqueuedIntegrationEvent>? OnEnqueue { get; init; }

    /// <summary>Records the event without a workflow correlation identifier.</summary>
    /// <param name="integrationEvent">The integration event to record.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <typeparam name="TIntegrationEvent">The integration event type.</typeparam>
    /// <returns>A completed task.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="integrationEvent" /> is <see langword="null" />.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="ct" /> is cancelled.</exception>
    public ValueTask Enqueue<TIntegrationEvent>(TIntegrationEvent integrationEvent, CancellationToken ct)
        where TIntegrationEvent : IIntegrationEvent
    {
        Record(integrationEvent, workflowCorrelationId: null, ct);
        return ValueTask.CompletedTask;
    }

    /// <summary>Records the event with its workflow correlation identifier.</summary>
    /// <param name="integrationEvent">The integration event to record.</param>
    /// <param name="workflowCorrelationId">The nonempty identifier shared by events in one workflow.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <typeparam name="TIntegrationEvent">The integration event type.</typeparam>
    /// <returns>A completed task.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="integrationEvent" /> is <see langword="null" />.</exception>
    /// <exception cref="ArgumentException"><paramref name="workflowCorrelationId" /> is empty, as the durable outbox rejects it.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="ct" /> is cancelled.</exception>
    public ValueTask Enqueue<TIntegrationEvent>(
        TIntegrationEvent integrationEvent, Guid workflowCorrelationId, CancellationToken ct)
        where TIntegrationEvent : IIntegrationEvent
    {
        if (workflowCorrelationId == Guid.Empty)
        {
            throw new ArgumentException("Workflow correlation ID must not be empty.", nameof(workflowCorrelationId));
        }

        Record(integrationEvent, workflowCorrelationId, ct);
        return ValueTask.CompletedTask;
    }

    private void Record<TIntegrationEvent>(TIntegrationEvent integrationEvent, Guid? workflowCorrelationId, CancellationToken ct)
        where TIntegrationEvent : IIntegrationEvent
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);
        ct.ThrowIfCancellationRequested();

        var record = new EnqueuedIntegrationEvent(integrationEvent, workflowCorrelationId);
        lock (gate)
        {
            enqueued.Add(record);
        }

        OnEnqueue?.Invoke(record);
    }
}
