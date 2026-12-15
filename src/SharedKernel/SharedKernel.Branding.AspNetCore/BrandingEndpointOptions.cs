using SharedKernel.Results;

namespace SharedKernel.Branding.AspNetCore;

/// <summary>
/// Configures the Branding HTTP endpoints: the policy the application owns (fonts, defaults, authorization policy names, limits)
/// while the module owns the routes, caching, conditional writes and logo upload.
/// </summary>
public sealed class BrandingEndpointOptions
{
    /// <summary>Gets or sets the font families settings may use; each value is the canonical casing.</summary>
    public required IReadOnlyCollection<string> AllowedFontFamilies { get; set; }

    /// <summary>Gets or sets the settings the public read returns before the first revision exists.</summary>
    public required BrandingSettingsDto DefaultSettings { get; set; }

    /// <summary>Gets or sets the authorization policy that guards reading the management settings.</summary>
    public required string ReadPolicy { get; set; }

    /// <summary>Gets or sets the authorization policy that guards changing settings and the logo.</summary>
    public required string WritePolicy { get; set; }

    /// <summary>
    /// Gets or sets an extra rule every saved settings document must pass, such as readable contrast between its colours.
    /// Return a failure with validation errors keyed by the <see cref="BrandingSettingsDto" /> property names.
    /// </summary>
    public Func<BrandingSettingsDto, Result> AdditionalValidation { get; set; } = static _ => Result.Ok();

    /// <summary>Gets or sets the name of the CORS policy the Branding routes require.</summary>
    public string CorsPolicyName { get; set; } = "branding-api-cors";

    /// <summary>Gets or sets the configuration section that lists the allowed CORS origins.</summary>
    public string CorsAllowedOriginsSection { get; set; } = "Security:Cors:AllowedOrigins";

    /// <summary>Gets or sets the rate limit policy name of public reads.</summary>
    public string PublicReadRateLimitPolicy { get; set; } = "branding-public-read";

    /// <summary>Gets or sets the rate limit policy name of management requests.</summary>
    public string MutationRateLimitPolicy { get; set; } = "branding-mutation";

    /// <summary>Gets or sets the requests one visitor may make per minute on public reads, across every replica.</summary>
    public int PublicReadPermitLimit { get; set; } = 240;

    /// <summary>Gets or sets the requests one visitor may make per minute on management routes, per process.</summary>
    public int MutationPermitLimit { get; set; } = 20;

    /// <summary>Gets or sets the request deadline of a logo upload.</summary>
    public TimeSpan LogoUploadTimeout { get; set; } = TimeSpan.FromMinutes(1);

    /// <summary>Gets or sets the bounds of an uploaded logo.</summary>
    public BrandingLogoIntakeOptions Logo { get; set; } = new();
}
