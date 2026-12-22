using SharedKernel.BuildingBlocks;
using SharedKernel.Idempotency;

namespace SharedKernel.Messaging.IntegrationEvents.EntityFrameworkCore;

/// <summary>
/// Applies inbox-style idempotency around an integration event handler: an event whose earlier delivery completed is
/// skipped and recorded as a duplicate, and any other delivery runs the handler and then completes the inbox entry.
/// </summary>
/// <typeparam name="TIntegrationEvent">The integration event type.</typeparam>
/// <remarks>
/// A failed delivery leaves its inbox entry started and holds nothing, so the next delivery runs the handler again. A
/// delivery that finds the entry started by a concurrent one fails, so the inbox retries it later. No lock is taken.
/// </remarks>
public sealed class IdempotentIntegrationHandler<TIntegrationEvent> : IIntegrationEventHandler<TIntegrationEvent>
    where TIntegrationEvent : IIntegrationEvent
{
    // Only a completed delivery blocks a later one. A failed attempt leaves its entry started, and a hold would make the
    // inbox spend its attempts without running the handler.
    private static readonly TimeSpan NoExclusiveHold = TimeSpan.Zero;

    private readonly IIntegrationEventHandler<TIntegrationEvent> inner;
    private readonly IIdempotencyStore idempotencyStore;
    private readonly TimeProvider timeProvider;
    private readonly IIntegrationEventDuplicateRecorder duplicateRecorder;
    private readonly IntegrationEventHandlingTelemetry telemetry;
    private readonly IdempotencyScope scope;

    /// <summary>Initializes the decorator.</summary>
    /// <param name="inner">The handler that runs once per event.</param>
    /// <param name="idempotencyStore">The inbox store.</param>
    /// <param name="timeProvider">The clock for the inbox entry.</param>
    /// <param name="duplicateRecorder">Records a skipped duplicate.</param>
    /// <param name="options">The scope prefix and telemetry of the consumer.</param>
    /// <exception cref="ArgumentNullException">Thrown when an argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">Thrown when the scope prefix of <paramref name="options"/> is blank.</exception>
    public IdempotentIntegrationHandler(
        IIntegrationEventHandler<TIntegrationEvent> inner,
        IIdempotencyStore idempotencyStore,
        TimeProvider timeProvider,
        IIntegrationEventDuplicateRecorder duplicateRecorder,
        IdempotentIntegrationEventOptions options)
    {
        ArgumentNullException.ThrowIfNull(inner);
        ArgumentNullException.ThrowIfNull(idempotencyStore);
        ArgumentNullException.ThrowIfNull(timeProvider);
        ArgumentNullException.ThrowIfNull(duplicateRecorder);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(options.Telemetry);

        this.inner = inner;
        this.idempotencyStore = idempotencyStore;
        this.timeProvider = timeProvider;
        this.duplicateRecorder = duplicateRecorder;
        telemetry = options.Telemetry;
        scope = IdempotencyScope.From($"{options.InboxScopePrefix}{TIntegrationEvent.EventType}.v{TIntegrationEvent.EventVersion}");
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="integrationEvent"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">Thrown when another delivery of the event is still in progress.</exception>
    public async ValueTask Handle(TIntegrationEvent integrationEvent, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);

        var eventType = TIntegrationEvent.EventType;
        using var activity = telemetry.StartHandling(eventType, TIntegrationEvent.EventVersion);
        var key = integrationEvent.EventId.ToString("N");
        var operation = new IdempotencyOperation(scope, IdempotencyKey.From(key));
        try
        {
            var startResult = await idempotencyStore.TryStart(operation, timeProvider.GetUtcNow(), NoExclusiveHold, ct).ConfigureAwait(false);
            if (!startResult.Started)
            {
                if (startResult.ExistingEntry?.State is not IdempotencyEntryState.Completed)
                {
                    throw new InvalidOperationException($"Integration event '{integrationEvent.EventId}' is already being processed.");
                }

                try
                {
                    _ = await duplicateRecorder.Record(scope, integrationEvent.EventId, timeProvider.GetUtcNow(), ct).ConfigureAwait(false);
                }
                catch (Exception exception) when (exception.ShouldHandleAsFailure(ct))
                {
                    // WHY: The duplicate is skipped either way; only its observation is lost, and the counter says so.
                    telemetry.CountIdempotency(IntegrationEventHandlingTelemetry.OutcomeDuplicateObservationFailed);
                }

                telemetry.RecordSkipped(activity, eventType);

                return;
            }

            telemetry.RecordAcquired(activity, eventType);
            await inner.Handle(integrationEvent, ct).ConfigureAwait(false);
            await idempotencyStore.Complete(operation, timeProvider.GetUtcNow(), key, ct).ConfigureAwait(false);
            telemetry.RecordCompleted(activity, eventType);
        }
        catch (Exception exception) when (exception.ShouldHandleAsFailure(ct))
        {
            telemetry.RecordError(activity, eventType, exception);

            throw;
        }
    }
}
