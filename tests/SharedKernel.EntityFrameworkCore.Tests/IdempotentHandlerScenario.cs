using Microsoft.Extensions.Time.Testing;
using SharedKernel.Idempotency.EntityFrameworkCore;
using SharedKernel.Messaging.IntegrationEvents.EntityFrameworkCore;

namespace SharedKernel.EntityFrameworkCore.Tests;

/// <summary>
/// The inbox decorator over an empty in-memory idempotency store, a recording handler and duplicate recorder, a stopped clock
/// and one integration event that has not been delivered.
/// </summary>
internal sealed class IdempotentHandlerScenario : IAsyncDisposable
{
    private readonly ConsumerIdempotencyDbContext dbContext;

    private IdempotentHandlerScenario(Guid eventId, ConsumerIdempotencyDbContext dbContext)
    {
        this.dbContext = dbContext;
        Store = new EfIdempotencyStore<ConsumerIdempotencyDbContext>(dbContext);
        Handler = IdempotentIntegrationHandlerTestFactory.Create(Inner, dbContext, Recorder, Time, Telemetry);
        Event = new ConsumerTestIntegrationEvent(eventId, Time.GetUtcNow(), Guid.NewGuid(), "c", "n");
    }

    /// <summary>Gets the captured handling telemetry.</summary>
    public HandlingTelemetryCapture Telemetry { get; } = new();

    /// <summary>Gets the decorated handler, which counts the events it handles.</summary>
    public CountingIntegrationEventHandler Inner { get; } = new();

    /// <summary>Gets the recorder of skipped duplicates.</summary>
    public RecordingDuplicateRecorder Recorder { get; } = new();

    /// <summary>Gets the clock of the decorator.</summary>
    public FakeTimeProvider Time { get; } = new(new DateTimeOffset(2026, 6, 22, 12, 0, 0, TimeSpan.Zero));

    /// <summary>Gets the store that the decorator writes its entries to.</summary>
    public EfIdempotencyStore<ConsumerIdempotencyDbContext> Store { get; }

    /// <summary>Gets the decorator under test.</summary>
    public IdempotentIntegrationHandler<ConsumerTestIntegrationEvent> Handler { get; }

    /// <summary>Gets the event to deliver.</summary>
    public ConsumerTestIntegrationEvent Event { get; }

    /// <summary>Creates the scenario for an event with the given id.</summary>
    public static IdempotentHandlerScenario ForUndeliveredEvent(Guid eventId) =>
        new(eventId, ConsumerIdempotencyTestServices.Create());

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        Telemetry.Dispose();
        await dbContext.DisposeAsync();
    }
}
