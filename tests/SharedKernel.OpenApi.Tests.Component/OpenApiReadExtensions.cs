using Microsoft.OpenApi;

namespace SharedKernel.OpenApi.Tests.Component;

/// <summary>Reads the parts of a generated OpenAPI document that the tests then inspect.</summary>
internal static class OpenApiReadExtensions
{
    /// <summary>Gets the operation registered for <paramref name="method"/> at <paramref name="path"/>.</summary>
    /// <param name="document">The generated document.</param>
    /// <param name="path">The documented path, such as <c>/tours/{id}</c>.</param>
    /// <param name="method">The HTTP method of the operation.</param>
    public static OpenApiOperation OperationAt(this OpenApiDocument document, string path, HttpMethod method) =>
        document.Paths[path].ShouldNotBeNull().Operations.ShouldNotBeNull()[method].ShouldNotBeNull();

    /// <summary>Gets the only <c>If-Match</c> parameter of an operation.</summary>
    /// <param name="operation">The documented operation.</param>
    public static IOpenApiParameter IfMatchHeader(this OpenApiOperation operation) =>
        operation.Parameters.ShouldNotBeNull().Where(static parameter => parameter.Name == "If-Match").ShouldHaveSingleItem();
}
