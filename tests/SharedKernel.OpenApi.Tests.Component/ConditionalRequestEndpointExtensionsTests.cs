using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.OpenApi;
using Xunit;

namespace SharedKernel.OpenApi.Tests.Component;

/// <summary>
/// Verifies that conditional-request endpoints document the required <c>If-Match</c> header with their 400, 412 and 428 problems, and that
/// reads document the <c>ETag</c> they return.
/// </summary>
public sealed class ConditionalRequestEndpointExtensionsTests
{
    [Fact]
    public async Task A_conditional_write_documents_a_required_if_match_header_and_its_problems()
    {
        // Arrange
        var document = await OpenApiDocumentFactory.CreateDocument("settings", group =>
            group.MapPut("/item", () => TypedResults.Ok()).WithIfMatchPrecondition());

        // Act
        var operation = document.OperationAt("/settings/item", HttpMethod.Put);

        // Assert
        var header = operation.IfMatchHeader();
        header.In.ShouldBe(ParameterLocation.Header);
        header.Required.ShouldBeTrue();
        header.Description.ShouldBe(ConditionalRequestEndpointExtensions.IfMatchDescription);
        operation.ShouldDocumentOnlyStatuses("200", "400", "412", "428");
        operation.Responses.ShouldNotBeNull()["412"].Content.ShouldNotBeNull().Keys.ShouldContain("application/problem+json");
    }

    [Fact]
    public async Task A_create_or_update_documents_an_optional_if_match_header_and_the_same_problems()
    {
        // Arrange
        var document = await OpenApiDocumentFactory.CreateDocument("settings", group =>
            group.MapPut("/item", () => TypedResults.Ok()).WithIfMatchPrecondition(required: false));

        // Act
        var operation = document.OperationAt("/settings/item", HttpMethod.Put);

        // Assert
        var header = operation.IfMatchHeader();
        header.In.ShouldBe(ParameterLocation.Header);
        header.Required.ShouldBeFalse();
        header.Description.ShouldBe(ConditionalRequestEndpointExtensions.OptionalIfMatchDescription);
        operation.ShouldDocumentOnlyStatuses("200", "400", "412", "428");
    }

    [Fact]
    public async Task The_if_match_description_can_be_replaced()
    {
        // Arrange
        var document = await OpenApiDocumentFactory.CreateDocument("settings", group =>
            group.MapDelete("/item", () => TypedResults.NoContent()).WithIfMatchPrecondition("The tag of the latest GET."));

        // Act
        var operation = document.OperationAt("/settings/item", HttpMethod.Delete);

        // Assert
        operation.IfMatchHeader().Description.ShouldBe("The tag of the latest GET.");
    }

    [Fact]
    public async Task A_read_documents_the_entity_tag_header_of_its_success_response()
    {
        // Arrange
        var document = await OpenApiDocumentFactory.CreateDocument("settings", group =>
            group.MapGet("/item", () => TypedResults.Ok("value")).WithEntityTagResponseHeader());

        // Act
        var operation = document.OperationAt("/settings/item", HttpMethod.Get);

        // Assert
        var header = operation.Responses.ShouldNotBeNull()["200"].Headers.ShouldNotBeNull()["ETag"];
        header.Required.ShouldBeTrue();
        header.Description.ShouldBe(ConditionalRequestEndpointExtensions.EntityTagDescription);
    }
}
