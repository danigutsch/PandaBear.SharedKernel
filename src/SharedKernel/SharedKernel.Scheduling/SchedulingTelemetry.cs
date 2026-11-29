using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace SharedKernel.Scheduling;

/// <summary>
/// Defines stable telemetry names emitted by SharedKernel scheduling primitives.
/// </summary>
public static class SchedulingTelemetry
{
    /// <summary>
    /// Gets the shared activity source and meter name for scheduling operations.
    /// </summary>
    public static string Name => "SharedKernel.Scheduling";

    /// <summary>
    /// Gets the activity name for one polling drain cycle.
    /// </summary>
    public static string ActivityPollingCycle => "scheduling.poll";

    /// <summary>
    /// Gets the histogram name for polling cycle duration.
    /// </summary>
    public static string MetricPollingCycleDuration => "sharedkernel.scheduling.polling.cycle.duration";

    /// <summary>
    /// Gets the gauge name for elapsed time in a running polling service's current batch.
    /// </summary>
    public static string MetricPollingBatchActiveDuration => "sharedkernel.scheduling.polling.batch.active.duration";

    /// <summary>
    /// Gets the counter name for completed polling batches.
    /// </summary>
    public static string MetricPollingBatches => "sharedkernel.scheduling.polling.batches";

    /// <summary>
    /// Gets the counter name for processed polling work items.
    /// </summary>
    public static string MetricPollingItems => "sharedkernel.scheduling.polling.items";

    /// <summary>
    /// Gets the counter name for non-fatal polling failures.
    /// </summary>
    public static string MetricPollingFailures => "sharedkernel.scheduling.polling.failures";

    /// <summary>
    /// Gets the tag that captures the polling service name.
    /// </summary>
    public static string TagServiceName => "sharedkernel.scheduling.service.name";

    /// <summary>
    /// Gets the tag that captures operation outcome.
    /// </summary>
    public static string TagOutcome => "sharedkernel.scheduling.outcome";

    /// <summary>
    /// Gets the tag that captures processed item count.
    /// </summary>
    public static string TagItemCount => "sharedkernel.scheduling.item_count";

    /// <summary>
    /// Gets the semantic-convention tag that captures the full exception type name of failed polling work.
    /// </summary>
    public static string TagErrorType => "error.type";

    /// <summary>
    /// Gets the success outcome value.
    /// </summary>
    public static string OutcomeSuccess => "success";

    /// <summary>
    /// Gets the cancelled outcome value.
    /// </summary>
    public static string OutcomeCancelled => "cancelled";

    /// <summary>
    /// Gets the error outcome value.
    /// </summary>
    public static string OutcomeError => "error";

    /// <summary>Source of the polling activities.</summary>
    internal static ActivitySource ActivitySource { get; } = new(Name);

    /// <summary>Gets the process-wide meter of drains and polling services created without a meter factory.</summary>
    internal static Meter Meter => SchedulingInstruments.Shared.Meter;

    /// <summary>Gets the process-wide histogram of polling cycle durations, in seconds.</summary>
    internal static Histogram<double> PollingCycleDuration => SchedulingInstruments.Shared.PollingCycleDuration;

    /// <summary>Gets the process-wide counter of completed polling batches.</summary>
    internal static Counter<long> PollingBatches => SchedulingInstruments.Shared.PollingBatches;

    /// <summary>Gets the process-wide counter of processed polling work items.</summary>
    internal static Counter<long> PollingItems => SchedulingInstruments.Shared.PollingItems;

    /// <summary>Gets the process-wide counter of handled polling failures.</summary>
    internal static Counter<long> PollingFailures => SchedulingInstruments.Shared.PollingFailures;
}
