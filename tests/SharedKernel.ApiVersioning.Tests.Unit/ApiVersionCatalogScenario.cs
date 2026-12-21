namespace SharedKernel.ApiVersioning.Tests.Unit;

/// <summary>Starting states of an API version catalog.</summary>
internal static class ApiVersionCatalogScenario
{
    /// <summary>Creates a catalog of version 1 deprecated, version 2 active and version 3 retired.</summary>
    public static ApiVersionCatalog DeprecatedActiveAndRetired() => new(
    [
        new ApiVersionDefinition(new ApiVersion(1), ApiVersionStatus.Deprecated),
        new ApiVersionDefinition(new ApiVersion(2), ApiVersionStatus.Active),
        new ApiVersionDefinition(new ApiVersion(3), ApiVersionStatus.Retired)
    ]);
}
