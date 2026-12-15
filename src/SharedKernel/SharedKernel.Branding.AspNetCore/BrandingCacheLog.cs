namespace SharedKernel.Branding.AspNetCore;

/// <summary>Logs public Branding cache invalidation outcomes.</summary>
internal static partial class BrandingCacheLog
{
    [LoggerMessage(
        EventId = 4601,
        EventName = "PublicCacheAreaInvalidated",
        Level = LogLevel.Information,
        Message = "Invalidated public cache area {CacheArea}.")]
    public static partial void PublicCacheAreaInvalidated(this ILogger logger, string cacheArea);

    [LoggerMessage(
        EventId = 4602,
        EventName = "PublicCacheAreaInvalidationFailed",
        Level = LogLevel.Warning,
        Message = "Failed to invalidate public cache area {CacheArea}; failure type {FailureType}.")]
    public static partial void PublicCacheAreaInvalidationFailed(
        this ILogger logger,
        string cacheArea,
        string failureType);
}
