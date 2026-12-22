using Microsoft.AspNetCore.Routing;

namespace SharedKernel.ApiVersioning.AspNetCore.Tests.Component;

/// <summary>Names what the API version route tests expect of a mapped endpoint.</summary>
internal static class RouteEndpointShouldExtensions
{
    /// <summary>Asserts that the endpoint was mapped at exactly <paramref name="pattern"/>.</summary>
    /// <param name="endpoint">The mapped endpoint.</param>
    /// <param name="pattern">The expected raw route pattern.</param>
    public static void ShouldBeMappedAt(this RouteEndpoint endpoint, string pattern) => endpoint.RoutePattern.RawText.ShouldBe(pattern);

    /// <summary>Asserts that the endpoint carries <paramref name="version"/> as its API version metadata.</summary>
    /// <param name="endpoint">The mapped endpoint.</param>
    /// <param name="version">The expected API version definition.</param>
    public static void ShouldCarryVersion(this RouteEndpoint endpoint, ApiVersionDefinition version) =>
        endpoint.Metadata.GetMetadata<ApiVersionDefinition>().ShouldBe(version);
}
