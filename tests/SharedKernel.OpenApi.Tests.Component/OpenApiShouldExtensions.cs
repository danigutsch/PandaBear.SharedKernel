using Microsoft.OpenApi;

namespace SharedKernel.OpenApi.Tests.Component;

/// <summary>Names the expectations the OpenAPI tests state about generated documents.</summary>
internal static class OpenApiShouldExtensions
{
    /// <summary>Asserts that an operation is documented as protected: one security requirement and the 401 and 403 responses.</summary>
    /// <param name="operation">The documented operation.</param>
    public static void ShouldDocumentBearerAuthentication(this OpenApiOperation operation)
    {
        operation.Security.ShouldNotBeNull().ShouldHaveSingleItem();
        var responses = operation.Responses.ShouldNotBeNull();
        responses.ContainsKey("401").ShouldBeTrue();
        responses.ContainsKey("403").ShouldBeTrue();
    }

    /// <summary>Asserts that an operation is documented as open: no security requirement and no 401 or 403 response.</summary>
    /// <param name="operation">The documented operation.</param>
    public static void ShouldNotDocumentBearerAuthentication(this OpenApiOperation operation)
    {
        operation.Security.ShouldBeNull();
        var responses = operation.Responses.ShouldNotBeNull();
        responses.ContainsKey("401").ShouldBeFalse();
        responses.ContainsKey("403").ShouldBeFalse();
    }

    /// <summary>Asserts that the document declares no bearer security scheme.</summary>
    /// <param name="document">The generated document.</param>
    public static void ShouldNotDeclareBearerScheme(this OpenApiDocument document) =>
        (document.Components?.SecuritySchemes?.ContainsKey(OpenApiAuthenticationDefaults.BearerSecuritySchemeName) ?? false).ShouldBeFalse();

    /// <summary>Asserts that an operation documents exactly the given response status codes.</summary>
    /// <param name="operation">The documented operation.</param>
    /// <param name="statuses">The status codes in ordinal order.</param>
    public static void ShouldDocumentOnlyStatuses(this OpenApiOperation operation, params string[] statuses) =>
        operation.Responses.ShouldNotBeNull().Keys.Order(StringComparer.Ordinal).ToArray().ShouldBe(statuses);

    /// <summary>Asserts that a documented response has no header with the given name.</summary>
    /// <param name="response">The documented response.</param>
    /// <param name="header">The header name.</param>
    public static void ShouldNotDocumentHeader(this IOpenApiResponse response, string header) =>
        (response.Headers?.ContainsKey(header) ?? false).ShouldBeFalse();

    /// <summary>Asserts that a multipart schema is an object with its allOf entries folded into the named properties.</summary>
    /// <param name="schema">The multipart request body schema.</param>
    /// <param name="properties">The property names the schema must declare.</param>
    public static void ShouldBeFlattenedWithProperties(this OpenApiSchema schema, params string[] properties)
    {
        var declared = schema.Properties.ShouldNotBeNull();
        schema.AllOf.ShouldBeNull();
        foreach (var property in properties)
        {
            declared.Keys.ShouldContain(property);
        }
    }
}
