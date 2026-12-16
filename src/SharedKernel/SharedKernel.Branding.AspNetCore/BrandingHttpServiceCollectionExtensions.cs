using SharedKernel.AspNetCore;
using SharedKernel.AspNetCore.RateLimiting;
using SharedKernel.MalwareScanning;

namespace SharedKernel.Branding.AspNetCore;

/// <summary>Registers the services the Branding endpoints need.</summary>
public static class BrandingHttpServiceCollectionExtensions
{
    /// <summary>The request deadline policy for uploading a Branding logo.</summary>
    internal const string LogoUploadTimeoutPolicy = "branding-logo-upload";

    /// <summary>
    /// Adds the endpoint options, telemetry, the logo intake, the logo upload deadline, the CORS policy, the rate limit policies
    /// and the Branding boundary OpenAPI documents. The host registers an <see cref="IMalwareScanner" />, the Branding
    /// stores, the authorization policies named in the options, output caching, the shared fixed-window rate-limit
    /// registration (<c>AddSharedFixedWindowRateLimiting</c>) and the endpoint mapping.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configuration">The configuration that lists the allowed CORS origins.</param>
    /// <param name="options">The endpoint options.</param>
    /// <returns>The service collection.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public static IServiceCollection AddBrandingHttp(
        this IServiceCollection services,
        IConfiguration configuration,
        BrandingEndpointOptions options)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(options);

        services.AddSingleton(options);
        services.AddSingleton(options.Logo);
        services.AddSingleton<BrandingTelemetry>();
        services.AddSingleton<BrandingPublicCache>();
        services.AddScoped<IBrandingLogoIntake, BrandingLogoIntake>();
        services.AddRequestTimeouts(timeouts => timeouts.AddPolicy(LogoUploadTimeoutPolicy, options.LogoUploadTimeout));
        services.AddCors(cors => cors.AddConfiguredOriginsPolicy(
            options.CorsPolicyName,
            configuration.GetSection(options.CorsAllowedOriginsSection)));
        services.AddRateLimiter(limiter => limiter
            .AddSharedRemoteIpFixedWindowPolicy(options.PublicReadRateLimitPolicy, options.PublicReadPermitLimit, TimeSpan.FromMinutes(1))
            .AddRemoteIpFixedWindowPolicy(options.MutationRateLimitPolicy, options.MutationPermitLimit, TimeSpan.FromMinutes(1)));
        services.AddBrandingOpenApiDocuments();
        return services;
    }
}
