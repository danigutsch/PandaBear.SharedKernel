using System.Collections.Concurrent;
using System.Diagnostics.Metrics;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace SharedKernel.AspNetCore.RateLimiting;

/// <summary>
/// Reports how the shared fixed-window policies are enforced: a policy that stays process-local because no shared store is registered,
/// each decision taken on the process-local fallback while the store does not answer, and the store answering again.
/// </summary>
/// <remarks>
/// Each fallback is counted. An outage is logged once when it starts and once when the store answers again, with the policy and the
/// failure's type only, so a long outage does not flood the logs and no client address, store address or failure message is exported.
/// A failing logger, meter factory or listener never breaks a decision.
/// </remarks>
internal sealed partial class SharedFixedWindowTelemetry
{
    private readonly Counter<long>? _fallbacks;
    private readonly ILogger<SharedFixedWindowTelemetry> _logger;
    private readonly LogLevel _processLocalLevel;
    private readonly ConcurrentDictionary<string, byte> _processLocalPolicies = new(StringComparer.Ordinal);
    private int _unavailable;

    /// <summary>Creates the telemetry; a host outside the Development environment warns when a policy has no shared store.</summary>
    /// <param name="meterFactory">Creates the <see cref="RateLimitingTelemetry.MeterName"/> meter.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="environment">The host environment.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public SharedFixedWindowTelemetry(IMeterFactory meterFactory, ILogger<SharedFixedWindowTelemetry> logger, IHostEnvironment environment)
    {
        ArgumentNullException.ThrowIfNull(meterFactory);
        ArgumentNullException.ThrowIfNull(logger);
        ArgumentNullException.ThrowIfNull(environment);

        _logger = logger;
        _processLocalLevel = environment.IsDevelopment() ? LogLevel.Information : LogLevel.Warning;
        Counter<long>? fallbacks = null;
        TelemetryGuard.Run(() => fallbacks = meterFactory.Create(RateLimitingTelemetry.MeterName).CreateCounter<long>(
            RateLimitingTelemetry.SharedStoreFallbacksCounterName,
            unit: "{decision}",
            description: "Rate-limit decisions taken on the process-local allowance because the shared store did not answer."));
        _fallbacks = fallbacks;
    }

    /// <summary>Reports once per policy that its allowance is enforced by each process alone.</summary>
    /// <param name="policyName">The policy name.</param>
    public void ProcessLocal(string policyName)
    {
        if (_processLocalPolicies.TryAdd(policyName, 0))
        {
            TelemetryGuard.Run(() => LogNotConfigured(_logger, _processLocalLevel, policyName));
        }
    }

    /// <summary>Counts a decision taken on the process-local fallback and logs the start of an outage.</summary>
    /// <param name="policyName">The policy name.</param>
    /// <param name="exception">The store failure; only the type of its cause is logged.</param>
    /// <exception cref="ArgumentNullException"><paramref name="exception"/> is <see langword="null"/>.</exception>
    public void Unavailable(string policyName, SharedFixedWindowStoreUnavailableException exception)
    {
        ArgumentNullException.ThrowIfNull(exception);

        TelemetryGuard.Run(() => _fallbacks?.Add(1, new KeyValuePair<string, object?>(RateLimitingTelemetry.PolicyTag, policyName)));
        if (Interlocked.Exchange(ref _unavailable, 1) == 0)
        {
            var errorType = (exception.InnerException ?? exception).GetType().FullName;
            TelemetryGuard.Run(() => LogUnavailable(_logger, policyName, errorType));
        }
    }

    /// <summary>Logs the end of an outage when the shared store answers again.</summary>
    /// <param name="policyName">The policy name.</param>
    public void Answered(string policyName)
    {
        if (Volatile.Read(ref _unavailable) == 1 && Interlocked.Exchange(ref _unavailable, 0) == 1)
        {
            TelemetryGuard.Run(() => LogRestored(_logger, policyName));
        }
    }

    [LoggerMessage(EventId = RateLimitingTelemetry.SharedStoreNotConfiguredEventId, EventName = "SharedStoreNotConfigured",
        Message = "Rate-limit policy {Policy} enforces its allowance in each process: no shared fixed-window store is registered.")]
    private static partial void LogNotConfigured(ILogger logger, LogLevel level, string policy);

    [LoggerMessage(EventId = RateLimitingTelemetry.SharedStoreUnavailableEventId, EventName = "SharedStoreUnavailable", Level = LogLevel.Warning,
        Message = "The shared fixed-window store did not answer ({ErrorType}); rate-limit policy {Policy} uses the process-local allowance until it does.")]
    private static partial void LogUnavailable(ILogger logger, string policy, string? errorType);

    [LoggerMessage(EventId = RateLimitingTelemetry.SharedStoreRestoredEventId, EventName = "SharedStoreRestored", Level = LogLevel.Information,
        Message = "The shared fixed-window store answered again; rate-limit policy {Policy} uses the shared allowance.")]
    private static partial void LogRestored(ILogger logger, string policy);
}
