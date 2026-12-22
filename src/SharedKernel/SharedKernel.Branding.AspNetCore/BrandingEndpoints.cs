using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Net.Http.Headers;
using SharedKernel.ApiVersioning.AspNetCore;
using SharedKernel.HttpCaching.AspNetCore;
using SharedKernel.OpenApi;

namespace SharedKernel.Branding.AspNetCore;

/// <summary>Maps the public and management Branding HTTP endpoints.</summary>
public static class BrandingEndpoints
{
    /// <summary>
    /// Maps versioned public and management Branding routes with caching, rate limiting and authorization. Register the
    /// services with <see cref="BrandingHttpServiceCollectionExtensions.AddBrandingHttp" /> first.
    /// </summary>
    /// <param name="app">The endpoint route builder.</param>
    /// <returns>The endpoint route builder.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public static IEndpointRouteBuilder MapBrandingEndpoints(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        var options = app.ServiceProvider.GetRequiredService<BrandingEndpointOptions>();
        var versionedApi = app.MapApiVersionGroup(BrandingOpenApiDocuments.CurrentApiVersion);
        versionedApi.RequireCors(options.CorsPolicyName);
        var publicBranding = versionedApi.MapGroup($"/{BrandingRoutes.PublicSettingsPath}")
            .AllowAnonymous();
        var managementBranding = versionedApi.MapGroup($"/{BrandingRoutes.ManagementSettingsPath}")
            .WithNoStoreResponses();

        publicBranding.MapGet("/", BrandingPublicHandlers.GetPublicSettings)
            .WithName("GetPublicBrandingSettings")
            .CacheOutput(policy => policy.AddPolicy<BrandingCacheTelemetryPolicy>().Expire(BrandingHttpCache.PublicFreshness).Tag(BrandingHttpCache.PublicBrandingTag))
            .RequireRateLimiting(options.PublicReadRateLimitPolicy);
        publicBranding.MapGet(BrandingLogoPath.Template, BrandingPublicHandlers.GetLogo)
            .WithName("GetPublicBrandingLogo")
            .CacheOutput(policy => policy
                .With(context => !context.HttpContext.Request.Headers.ContainsKey(HeaderNames.IfMatch))
                .Expire(BrandingHttpCache.PublicFreshness)
                .SetVaryByQuery([])
                // WHY: Keep the exact address even when the output cache normalizes the request path.
                .SetVaryByRouteValue(BrandingLogoPath.HashParameter)
                .SetVaryByHeader(HeaderNames.Origin))
            .Produces<FileContentHttpResult>(StatusCodes.Status200OK, contentType: BrandingLogo.EncodedContentType)
            .Produces(StatusCodes.Status304NotModified)
            .Produces(StatusCodes.Status404NotFound)
            .RequireRateLimiting(options.PublicReadRateLimitPolicy);
        managementBranding.MapGet("/", BrandingManagementHandlers.GetManagementSettings)
            .WithName("GetManagementBrandingSettings")
            .Produces<BrandingManagementSettingsDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable)
            .WithEntityTagResponseHeader()
            .RequireRateLimiting(options.MutationRateLimitPolicy)
            .RequireAuthorization(options.ReadPolicy);
        managementBranding.MapPut("/", BrandingManagementHandlers.SaveSettings)
            .WithName("SaveBrandingSettings")
            .Produces<BrandingManagementSettingsDto>(StatusCodes.Status200OK)
            .WithIfMatchPrecondition()
            .RequireRateLimiting(options.MutationRateLimitPolicy)
            .RequireAuthorization(options.WritePolicy);
        managementBranding.MapPut(BrandingLogoPath.ManagementTemplate, BrandingManagementHandlers.UploadLogo)
            .WithName("UploadBrandingLogo")
            .Accepts<byte[]>("image/png", "image/jpeg", "image/webp")
            .Produces<BrandingManagementSettingsDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable)
            .Produces(StatusCodes.Status504GatewayTimeout)
            .WithMetadata(new RequestSizeLimitAttribute(options.Logo.MaxUploadBytes))
            .WithRequestTimeout(BrandingHttpServiceCollectionExtensions.LogoUploadTimeoutPolicy)
            .WithIfMatchPrecondition()
            .RequireRateLimiting(options.MutationRateLimitPolicy)
            .RequireAuthorization(options.WritePolicy);

        managementBranding.MapDelete(BrandingLogoPath.ManagementTemplate, BrandingManagementHandlers.RemoveLogo)
            .WithName("RemoveBrandingLogo")
            .Produces<BrandingManagementSettingsDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable)
            .WithIfMatchPrecondition()
            .RequireRateLimiting(options.MutationRateLimitPolicy)
            .RequireAuthorization(options.WritePolicy);

        return app;
    }
}
