using System.Diagnostics.Metrics;

namespace SharedKernel.AspNetCore.Conversions;

/// <summary>Counts the conversion events that were not delivered, by target and reason. A failing meter or listener never reaches the caller.</summary>
internal sealed class ConversionMetrics
{
    private Counter<long>? _dropped;

    /// <summary>Initializes the counter from the host's meter factory.</summary>
    /// <param name="meterFactory">The factory that owns the meter.</param>
    public ConversionMetrics(IMeterFactory meterFactory) =>
        TelemetryGuard.Run(() => _dropped = meterFactory.Create(ConversionTelemetry.MeterName).CreateCounter<long>(
            ConversionTelemetry.DroppedEventsCounterName,
            unit: "{event}",
            description: "Conversion events that were not delivered to a target, by target and reason."));

    /// <summary>Counts dropped events.</summary>
    /// <param name="target">The name of the target that did not receive them.</param>
    /// <param name="reason">One of the reason values of <see cref="ConversionTelemetry"/>.</param>
    /// <param name="count">How many were dropped.</param>
    public void Dropped(string target, string reason, int count = 1) =>
        TelemetryGuard.Run(() => _dropped?.Add(
            count,
            new KeyValuePair<string, object?>(ConversionTelemetry.TargetTag, target),
            new KeyValuePair<string, object?>(ConversionTelemetry.ReasonTag, reason)));
}
