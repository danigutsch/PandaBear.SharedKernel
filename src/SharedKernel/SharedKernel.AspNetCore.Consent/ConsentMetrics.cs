using System.Diagnostics.Metrics;

namespace SharedKernel.AspNetCore.Consent;

/// <summary>Counts undeclared and blocked cookies, visitor decisions and records that were not stored. A failing meter or listener never reaches the caller.</summary>
internal sealed class ConsentMetrics
{
    private Counter<long>? _undeclared;
    private Counter<long>? _blocked;
    private Counter<long>? _decisions;
    private Counter<long>? _recordFailures;

    /// <summary>Initializes the counters from the host's meter factory.</summary>
    /// <param name="meterFactory">The factory that owns the meter.</param>
    public ConsentMetrics(IMeterFactory meterFactory) =>
        TelemetryGuard.Run(() =>
        {
            var meter = meterFactory.Create(ConsentTelemetry.MeterName);
            _undeclared = meter.CreateCounter<long>(
                ConsentTelemetry.UndeclaredCookiesCounterName,
                unit: "{cookie}",
                description: "Cookies that a response set although no privacy declaration covers them.");
            _blocked = meter.CreateCounter<long>(
                ConsentTelemetry.BlockedCookiesCounterName,
                unit: "{cookie}",
                description: "Cookies removed from a response because the visitor did not consent to their category.");
            _decisions = meter.CreateCounter<long>(
                ConsentTelemetry.DecisionsCounterName,
                unit: "{decision}",
                description: "Decisions that visitors made through the consent endpoints.");
            _recordFailures = meter.CreateCounter<long>(
                ConsentTelemetry.RecordFailuresCounterName,
                unit: "{record}",
                description: "Decisions whose record the consent record store did not store, because it failed or did not answer in time.");
        });

    /// <summary>Counts a cookie that no declaration covers.</summary>
    public void Undeclared() => TelemetryGuard.Run(() => _undeclared?.Add(1));

    /// <summary>Counts a cookie that was removed because its category was not granted.</summary>
    /// <param name="category">The category name of the cookie.</param>
    public void Blocked(string category) =>
        TelemetryGuard.Run(() => _blocked?.Add(1, new KeyValuePair<string, object?>(ConsentTelemetry.CategoryTag, category)));

    /// <summary>Counts a decision.</summary>
    /// <param name="decision">One of the decision values of <see cref="ConsentTelemetry"/>.</param>
    public void Decided(string decision) =>
        TelemetryGuard.Run(() => _decisions?.Add(1, new KeyValuePair<string, object?>(ConsentTelemetry.DecisionTag, decision)));

    /// <summary>Counts a decision whose record was not stored.</summary>
    public void RecordFailed() => TelemetryGuard.Run(() => _recordFailures?.Add(1));
}
