namespace SharedKernel.AspNetCore.RateLimiting;

/// <summary>
/// Names the meter, counters, tag and log event identifiers of the rate-limit rejections and the shared fixed-window policies, so a host
/// can alert on throttled clients or an unavailable shared store without copying string literals. No measurement or log entry carries a
/// client address or a store address.
/// </summary>
public static class RateLimitingTelemetry
{
    /// <summary>The name of the meter, registered by <c>AddInstrumentation</c> through its <c>SharedKernel.*</c> pattern.</summary>
    public const string MeterName = "SharedKernel.AspNetCore.RateLimiting";

    /// <summary>The counter of rate-limit rejections, tagged with <see cref="PolicyTag"/>.</summary>
    public const string RejectionsCounterName = "sharedkernel.aspnetcore.rate_limit.rejections";

    /// <summary>
    /// The counter of rate-limit decisions taken on the process-local allowance because the shared store did not answer, tagged with
    /// <see cref="PolicyTag"/>.
    /// </summary>
    public const string SharedStoreFallbacksCounterName = "sharedkernel.aspnetcore.rate_limit.shared_store.fallbacks";

    /// <summary>The tag that carries the application-owned rate-limit policy name, or <see cref="NoPolicy"/>.</summary>
    public const string PolicyTag = "sharedkernel.aspnetcore.rate_limit.policy";

    /// <summary>The policy reported when a rejection did not come from a named policy.</summary>
    public const string NoPolicy = "none";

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

    /// <summary>The log event identifier, at warning level, of a rate-limit rejection.</summary>
    public const int RejectionEventId = 4404;
}
