using System.Text.Json;

namespace SharedKernel.EventSourcing.Tests.Unit;

/// <summary>Builds the runners and serializers that the event-sourcing tests share, and waits for asynchronous work.</summary>
internal static class EventSourcingTestFactory
{
    /// <summary>The event type name of <see cref="NameChanged"/>.</summary>
    public const string NameChangedType = "orders.name-changed.v1";

    /// <summary>The event type name of <see cref="TourPublished"/>.</summary>
    public const string TourPublishedType = "orders.tour-published.v1";

    /// <summary>Creates a serializer that handles both test events.</summary>
    public static RegisteredEventSerializer CreateSerializer() => RegisteredEventSerializer.CreateBuilder()
        .Add(NameChangedType, TestEventJsonContext.Default.NameChanged)
        .Add(TourPublishedType, TestEventJsonContext.Default.TourPublished)
        .Build();

    /// <summary>Rejects a tour whose identifier is <c>bad</c>, as a read validation does.</summary>
    /// <param name="published">The event that was read.</param>
    public static void RejectBadTour(TourPublished published)
    {
        if (published.TourId == "bad")
        {
            throw new JsonException("The tour is not canonical.");
        }
    }

    /// <summary>Creates a runner over fakes with the telemetry of a capture.</summary>
    public static ProjectionRunner CreateRunner(
        ListEventStore store,
        MemoryCheckpointStore checkpoints,
        IEnumerable<IProjection> projections,
        ProjectionTelemetryCapture capture,
        int batchSize = 100) =>
        new(store, checkpoints, projections, new ProjectionRunnerOptions(capture.Telemetry, "test-projections") { BatchSize = batchSize });

    /// <summary>Waits until a condition holds.</summary>
    /// <exception cref="TimeoutException">The condition did not hold within thirty seconds.</exception>
    public static async Task WaitFor(Func<bool> condition, CancellationToken ct)
    {
        var deadline = TimeProvider.System.GetUtcNow().AddSeconds(30);
        while (!condition())
        {
            if (TimeProvider.System.GetUtcNow() > deadline)
            {
                throw new TimeoutException("The condition did not hold in time.");
            }

            await Task.Delay(10, ct);
        }
    }
}
