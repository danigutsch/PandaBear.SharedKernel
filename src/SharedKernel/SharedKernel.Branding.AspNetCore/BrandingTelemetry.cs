using System.Diagnostics.Metrics;

namespace SharedKernel.Branding.AspNetCore;

/// <summary>
/// Emits Branding public-cache metrics. Instruments carry an outcome or the source revision only, never Branding values.
/// </summary>
internal sealed class BrandingTelemetry : IDisposable
{
    /// <summary>Instrument name counting public requests by cache outcome.</summary>
    public const string CacheRequests = "sharedkernel.branding.cache.requests";

    /// <summary>Instrument name counting cache invalidations by outcome.</summary>
    public const string CacheInvalidations = "sharedkernel.branding.cache.invalidations";

    /// <summary>Instrument name of the latest observed source revision gauge.</summary>
    public const string SourceRevision = "sharedkernel.branding.settings.source_revision";

    /// <summary>Attribute key of the cache or invalidation outcome.</summary>
    public const string Outcome = "sharedkernel.branding.outcome";

    private readonly Meter meter;

    private readonly Counter<long> cacheRequests;

    private readonly Counter<long> cacheInvalidations;

    private long sourceRevision;

    /// <summary>Creates the meter and its instruments from the given factory.</summary>
    /// <exception cref="ArgumentNullException"><paramref name="meterFactory"/> is <see langword="null"/>.</exception>
    public BrandingTelemetry(IMeterFactory meterFactory)
    {
        ArgumentNullException.ThrowIfNull(meterFactory);

        meter = meterFactory.Create(BrandingTelemetryNames.Name);
        cacheRequests = meter.CreateCounter<long>(CacheRequests, "{request}", "Public Branding requests by cache outcome.");
        cacheInvalidations = meter.CreateCounter<long>(CacheInvalidations, "{invalidation}", "Public Branding cache invalidations by outcome.");
        _ = meter.CreateObservableGauge(
            SourceRevision,
            ReadSourceRevision,
            unit: "{revision}",
            description: "Latest Branding source revision this instance committed or read.");
    }

    private long ReadSourceRevision() => Volatile.Read(ref sourceRevision);

    /// <inheritdoc />
    public void Dispose() => meter.Dispose();

    /// <summary>Counts a public request served from the cache.</summary>
    public void CacheHit() => cacheRequests.Add(1, new KeyValuePair<string, object?>(Outcome, "hit"));

    /// <summary>Counts a public request that missed the cache.</summary>
    public void CacheMiss() => cacheRequests.Add(1, new KeyValuePair<string, object?>(Outcome, "miss"));

    /// <summary>Counts a cache invalidation as succeeded or failed.</summary>
    public void Invalidation(bool succeeded) =>
        cacheInvalidations.Add(1, new KeyValuePair<string, object?>(Outcome, succeeded ? "succeeded" : "failed"));

    /// <summary>Records a revision, keeping only the highest value seen.</summary>
    public void ObserveRevision(long revision)
    {
        long current;
        do
        {
            current = Volatile.Read(ref sourceRevision);
        }
        while (revision > current && Interlocked.CompareExchange(ref sourceRevision, revision, current) != current);
    }
}
