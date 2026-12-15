namespace SharedKernel.Branding.Tests.Unit;

/// <summary>
/// Trait values that tag the branding tests by component and capability.
/// </summary>
internal static class TestTraits
{
    /// <summary>
    /// Component trait value naming the branding package.
    /// </summary>
    public const string BrandingComponent = "SharedKernel.Branding";
    /// <summary>
    /// Capability trait value for the branding validation tests.
    /// </summary>
    public const string ValidationCapability = "BrandingValidation";
    /// <summary>
    /// Capability trait value for the branding API client tests.
    /// </summary>
    public const string ApiClientCapability = "BrandingApiClient";
    /// <summary>
    /// Capability trait value for the revisioned management client tests.
    /// </summary>
    public const string ManagementClientCapability = "BrandingManagementClient";
    /// <summary>
    /// Capability trait value for the integration event contract tests.
    /// </summary>
    public const string EventContractCapability = "BrandingEventContract";
    /// <summary>
    /// Capability trait value for the consumer projection tests.
    /// </summary>
    public const string ProjectionCapability = "BrandingProjection";
    /// <summary>
    /// Capability trait value for the content-addressed logo tests.
    /// </summary>
    public const string LogoCapability = "BrandingLogo";
}
