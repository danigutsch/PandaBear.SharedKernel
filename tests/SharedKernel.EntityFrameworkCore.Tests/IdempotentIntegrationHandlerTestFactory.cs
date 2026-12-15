using SharedKernel.Idempotency.EntityFrameworkCore;
using SharedKernel.Messaging.IntegrationEvents.EntityFrameworkCore;

namespace SharedKernel.EntityFrameworkCore.Tests;

/// <summary>Builds the decorator under test over an in-memory idempotency store.</summary>
internal static class IdempotentIntegrationHandlerTestFactory
{
    /// <summary>The inbox scope prefix of the test consumer.</summary>
    public const string ScopePrefix = "orders.integration-event.";

    /// <summary>Creates the decorator over the context, recorder, clock and telemetry.</summary>
    public static IdempotentIntegrationHandler<ConsumerTestIntegrationEvent> Create(
        CountingIntegrationEventHandler inner,
        ConsumerIdempotencyDbContext dbContext,
        RecordingDuplicateRecorder recorder,
        TimeProvider time,
        HandlingTelemetryCapture telemetry) =>
        new(
            inner,
            new EfIdempotencyStore<ConsumerIdempotencyDbContext>(dbContext),
            time,
            recorder,
            new IdempotentIntegrationEventOptions(ScopePrefix, telemetry.Telemetry));
}
