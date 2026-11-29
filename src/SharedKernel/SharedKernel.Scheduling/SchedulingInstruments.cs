using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Diagnostics.Metrics;
using System.Runtime.CompilerServices;

namespace SharedKernel.Scheduling;

/// <summary>
/// The scheduling meter and its instruments, with the drains its active-batch gauge observes. A meter factory, one per
/// dependency-injection container, gets instruments of its own, so the gauge of one host never reports the drains of another
/// host in the same process; drains created without a factory share the process-wide instruments.
/// </summary>
internal sealed class SchedulingInstruments
{
    private static readonly ConditionalWeakTable<IMeterFactory, SchedulingInstruments> ByFactory = new();
    private static readonly Lock ByFactoryLock = new();

    private readonly ConcurrentDictionary<BatchDrainExecution, (string ServiceName, CancellationToken StoppingToken)> batchDrains =
        new(ReferenceEqualityComparer.Instance);

    private SchedulingInstruments(Meter meter)
    {
        Meter = meter;
        PollingCycleDuration = meter.CreateHistogram(
            SchedulingTelemetry.MetricPollingCycleDuration,
            "s",
            "Duration of one polling drain cycle.",
            advice: DurationBuckets.Advice);
        PollingBatches = meter.CreateCounter<long>(
            SchedulingTelemetry.MetricPollingBatches,
            "{batch}",
            "Completed polling batches.");
        PollingItems = meter.CreateCounter<long>(
            SchedulingTelemetry.MetricPollingItems,
            "{item}",
            "Processed polling work items.");
        PollingFailures = meter.CreateCounter<long>(
            SchedulingTelemetry.MetricPollingFailures,
            "{failure}",
            "Non-fatal polling failures.");
        _ = meter.CreateObservableGauge(
            SchedulingTelemetry.MetricPollingBatchActiveDuration,
            ObservePollingBatchActiveDurations,
            "s",
            "Elapsed duration of the longest active batch for each running polling service.");
    }

    /// <summary>Gets the process-wide instruments of drains created without a meter factory.</summary>
    [SuppressMessage(
        "Reliability",
        "CA2000:Dispose objects before losing scope",
        Justification = "The process-wide meter lives as long as the process, as the static meter it replaces did.")]
    internal static SchedulingInstruments Shared { get; } = new(new Meter(SchedulingTelemetry.Name));

    /// <summary>Gets the meter that owns the instruments.</summary>
    internal Meter Meter { get; }

    /// <summary>Records how long one polling drain cycle took, in seconds.</summary>
    internal Histogram<double> PollingCycleDuration { get; }

    /// <summary>Counts polling batches that completed.</summary>
    internal Counter<long> PollingBatches { get; }

    /// <summary>Counts work items processed by polling.</summary>
    internal Counter<long> PollingItems { get; }

    /// <summary>Counts polling failures that were handled without stopping the poller.</summary>
    internal Counter<long> PollingFailures { get; }

    /// <summary>Gets the instruments of a meter factory, creating its scheduling meter on first use; the factory owns the meter.</summary>
    /// <param name="meterFactory">The meter factory of one dependency-injection container.</param>
    /// <returns>The instruments that every drain of that factory shares.</returns>
    [SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The meter factory owns and disposes the meter.")]
    internal static SchedulingInstruments For(IMeterFactory meterFactory)
    {
        lock (ByFactoryLock)
        {
            if (!ByFactory.TryGetValue(meterFactory, out var instruments))
            {
                instruments = new SchedulingInstruments(meterFactory.Create(new MeterOptions(SchedulingTelemetry.Name)));
                ByFactory.Add(meterFactory, instruments);
            }

            return instruments;
        }
    }

    /// <summary>Begins observing a drain for the duration of its owner's lifetime.</summary>
    /// <param name="drain">The drain.</param>
    /// <param name="serviceName">The drain's stable service name.</param>
    /// <param name="stoppingToken">Signalled when the drain's owner stops; a stopping drain is no longer reported.</param>
    internal void RegisterBatchDrain(BatchDrainExecution drain, string serviceName, CancellationToken stoppingToken) =>
        batchDrains.TryAdd(drain, (serviceName, stoppingToken));

    /// <summary>Stops observing a drain whose owner has stopped.</summary>
    /// <param name="drain">The drain.</param>
    internal void UnregisterBatchDrain(BatchDrainExecution drain) =>
        batchDrains.TryRemove(drain, out _);

    private IEnumerable<Measurement<double>> ObservePollingBatchActiveDurations() =>
        batchDrains
            .Where(entry => !entry.Value.StoppingToken.IsCancellationRequested)
            .GroupBy(entry => entry.Value.ServiceName, StringComparer.Ordinal)
            .Select(group => new Measurement<double>(
                group.Max(entry => entry.Key.GetActiveBatchDurationSeconds()),
                new KeyValuePair<string, object?>(SchedulingTelemetry.TagServiceName, group.Key)));
}
