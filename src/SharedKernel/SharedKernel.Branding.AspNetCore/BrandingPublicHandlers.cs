using Microsoft.Net.Http.Headers;
using SharedKernel.HttpCaching.AspNetCore;

namespace SharedKernel.Branding.AspNetCore;

/// <summary>Handles the public Branding routes: the cached settings and the content-addressed logo.</summary>
internal static class BrandingPublicHandlers
{
    /// <summary>Returns the public settings, or the defaults before the first revision.</summary>
    internal static async Task<IResult> GetPublicSettings(
        IBrandingSettingsStore store,
        BrandingEndpointOptions options,
        BrandingTelemetry telemetry,
        HttpContext httpContext,
        CancellationToken ct)
    {
        telemetry.CacheMiss();
        var settings = await GetSettingsOrDefault(store, options, ct).ConfigureAwait(false);
        BrandingHttpCache.SetPublicHeaders(httpContext);
        return TypedResults.Ok(BrandingResponses.ToDto(settings));
    }

    /// <summary>Returns the logo that the content address names, as an immutable response.</summary>
    internal static async Task<IResult> GetLogo(
        string sha256,
        IBrandingSettingsRevisionStore store,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (!BrandingLogoPath.IsContentAddress(sha256) || await store.GetLogo(sha256, ct).ConfigureAwait(false) is not { } logo)
        {
            return TypedResults.NotFound();
        }

        HttpCacheHeaders.SetImmutable(httpContext);
        httpContext.Response.Headers.XContentTypeOptions = "nosniff";
        return TypedResults.Bytes(logo.Content, logo.ContentType, entityTag: new EntityTagHeaderValue($"\"{logo.Sha256}\""));
    }

    private static async Task<BrandingSettings> GetSettingsOrDefault(
        IBrandingSettingsStore store,
        BrandingEndpointOptions options,
        CancellationToken ct)
    {
        if (await store.GetSettings(ct).ConfigureAwait(false) is { } stored)
        {
            return stored;
        }

        var created = BrandingSettings.Create(options.DefaultSettings, options.AllowedFontFamilies);
        return created.IsSuccess
            ? created.Value
            : throw new InvalidOperationException("The default Branding settings are not valid for the allowed font families.");
    }
}
