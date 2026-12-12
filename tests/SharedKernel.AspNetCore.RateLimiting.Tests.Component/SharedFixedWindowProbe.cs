using Microsoft.Extensions.Hosting.Internal;

namespace SharedKernel.AspNetCore.RateLimiting.Tests.Component;

/// <summary>Owns shared fixed-window telemetry with a recording logger and a meter collector, and creates limiters that report to it.</summary>
internal sealed class SharedFixedWindowProbe : IDisposable
{
    /// <summary>The policy name of the limiters the probe creates.</summary>
    public const string PolicyName = "visitors";

    /// <summary>Creates the telemetry of a host in the given environment.</summary>
    /// <param name="environmentName">The host environment name.</param>
    public SharedFixedWindowProbe(string environmentName = "Production")
    {
        Telemetry = new SharedFixedWindowTelemetry(Meters, Logger, new HostingEnvironment { EnvironmentName = environmentName });
    }

    /// <summary>Gets the collector of the package meter.</summary>
    public MeterCollector Meters { get; } = new(RateLimitingTelemetry.MeterName);

    /// <summary>Gets the logger the telemetry writes to.</summary>
    public RecordingLogger<SharedFixedWindowTelemetry> Logger { get; } = new();

    /// <summary>Gets the telemetry under test.</summary>
    public SharedFixedWindowTelemetry Telemetry { get; }

    /// <summary>Gets the policy of each counted fallback, in order.</summary>
    public IReadOnlyList<object?> FallbackPolicies =>
        [.. Meters.Measurements.Where(static measurement => measurement.Instrument == RateLimitingTelemetry.SharedStoreFallbacksCounterName)
            .Select(static measurement => measurement.Tags.GetValueOrDefault(RateLimitingTelemetry.PolicyTag))];

    /// <summary>Creates a limiter of the <see cref="PolicyName"/> policy with a one-minute window that counts under the given store key.</summary>
    /// <param name="store">The shared store.</param>
    /// <param name="permitLimit">The permits each window allows.</param>
    /// <param name="storeKey">The store key of the partition.</param>
    /// <returns>The limiter.</returns>
    public SharedFixedWindowRateLimiter CreateLimiter(ISharedFixedWindowStore store, int permitLimit, string storeKey = "visitor") =>
        new(PolicyName, storeKey, permitLimit, TimeSpan.FromMinutes(1), store, Telemetry);

    /// <inheritdoc />
    public void Dispose() => Meters.Dispose();
}
