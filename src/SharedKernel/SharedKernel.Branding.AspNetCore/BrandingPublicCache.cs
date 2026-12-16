using Microsoft.AspNetCore.OutputCaching;
using SharedKernel.BuildingBlocks;

namespace SharedKernel.Branding.AspNetCore;

/// <summary>Evicts the cached public Branding responses after a revision is stored, and reports the outcome.</summary>
/// <param name="outputCacheStore">The output cache that holds the public responses.</param>
/// <param name="telemetry">The Branding metrics.</param>
/// <param name="logger">The logger of the eviction outcome.</param>
internal sealed class BrandingPublicCache(IOutputCacheStore outputCacheStore, BrandingTelemetry telemetry, ILogger<BrandingAspNetCoreMarker> logger)
{
    /// <summary>Evicts every response tagged as public Branding. A failed eviction is logged and counted, not thrown.</summary>
    public async Task Invalidate()
    {
        try
        {
            await outputCacheStore
                .EvictByTagAsync(BrandingHttpCache.PublicBrandingTag, CancellationToken.None)
                .ConfigureAwait(false);
            telemetry.Invalidation(succeeded: true);
            logger.PublicCacheAreaInvalidated(BrandingHttpCache.PublicBrandingArea);
        }
        catch (Exception exception) when (exception.ShouldHandleAsFailure(CancellationToken.None))
        {
            telemetry.Invalidation(succeeded: false);
            logger.PublicCacheAreaInvalidationFailed(
                BrandingHttpCache.PublicBrandingArea,
                exception.GetType().Name);
        }
    }
}
