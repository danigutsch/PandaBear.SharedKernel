using SharedKernel.Testing.Metrics;

namespace SharedKernel.AspNetCore.Conversions.Tests.Component;

/// <summary>Reads the dropped-event measurements as <c>target/reason</c> pairs.</summary>
internal static class Measurements
{
    /// <summary>Lists each measurement as <c>target/reason=count</c>.</summary>
    /// <param name="meters">The collector.</param>
    /// <returns>The entries, in order.</returns>
    public static string[] Dropped(MeterCollector meters) =>
        [.. meters.Measurements.Select(static m => $"{m.Tags[ConversionTelemetry.TargetTag]}/{m.Tags[ConversionTelemetry.ReasonTag]}={m.Value}")];
}
