namespace SharedKernel.AspNetCore.RateLimiting;

/// <summary>
/// Names the meter, counter and log event identifiers of the shared fixed-window policies, so a host can alert on an unavailable shared
/// store without copying string literals. No measurement or log entry carries a client address or a store address.
/// </summary>
/// <remarks>
/// Rate-limit rejections are counted on the <c>SharedKernel.AspNetCore</c> meter; see <see cref="AspNetCoreTelemetry"/>. The fallback
/// counter is tagged with <see cref="AspNetCoreTelemetry.PolicyTag"/>, the same tag the rejections carry.
/// </remarks>
public static class RateLimitingTelemetry
{
    /// <summary>The name of the meter, registered by <c>AddInstrumentation</c> through its <c>SharedKernel.*</c> pattern.</summary>
    public const string MeterName = "SharedKernel.AspNetCore.RateLimiting";

    /// <summary>
    /// The counter of rate-limit decisions taken on the process-local allowance because the shared store did not answer, tagged with
    /// <see cref="AspNetCoreTelemetry.PolicyTag"/>.
    /// </summary>
    public const string SharedStoreFallbacksCounterName = "sharedkernel.aspnetcore.rate_limit.shared_store.fallbacks";

    /// <summary>
    /// The log event identifier, logged once per policy, of a shared policy that enforces its allowance in each process because no shared
    /// store is registered: information in the Development environment, a warning otherwise.
    /// </summary>
    public const int SharedStoreNotConfiguredEventId = 4401;

    /// <summary>
    /// The log event identifier, at warning level, of the start of a shared store outage; the entry carries the policy and the full type
    /// name of the failure only.
    /// </summary>
    public const int SharedStoreUnavailableEventId = 4402;

    /// <summary>The log event identifier, at information level, of the shared store answering again after an outage; the entry carries the policy.</summary>
    public const int SharedStoreRestoredEventId = 4403;
}
