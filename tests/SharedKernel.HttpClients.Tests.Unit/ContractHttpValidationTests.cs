using System.Net.Http.Headers;
using System.Net;
using System.Text.Json;
using System.Text;
using SharedKernel.Testing;

namespace SharedKernel.HttpClients.Tests.Unit;

/// <summary>Tests how contract HTTP validation turns failed responses into HTTP or validation exceptions and how it bounds and sanitizes validation problem bodies.</summary>
public sealed class ContractHttpValidationTests
{
    [Fact]
    public async Task Ensure_success_returns_when_response_is_successful()
    {
        // Arrange
        using var response = new HttpResponseMessage(HttpStatusCode.NoContent);

        // Act
        await ContractValidationProblem.Validate(response);

        // Assert
        response.IsSuccessStatusCode.ShouldBeTrue();
    }

    [Fact]
    public async Task Ensure_success_throws_HTTP_exception_for_non_validation_failures()
    {
        // Arrange
        using var response = new HttpResponseMessage(HttpStatusCode.NotFound);

        // Act
        Func<Task> validate = async () => await ContractValidationProblem.Validate(response);
        var exception = await validate.ShouldThrow<HttpRequestException>();

        // Assert
        exception.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Ensure_success_throws_validation_exception_with_errors_for_validation_problem()
    {
        // Arrange
        using var response = ContractValidationProblem.Response("""
                {
                  "errors": {
                    "Name": ["Name is required.", "Name is too short."],
                    "Email": ["Email is invalid."]
                  }
                }
                """);

        // Act
        Func<Task> validate = async () => await ContractValidationProblem.Validate(response);
        var exception = await validate.ShouldThrow<ContractValidationException>();

        // Assert
        exception.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        exception.ValidationErrors["Name"].ShouldBe(["Name is required.", "Name is too short."]);
        exception.ValidationErrors["Email"].ShouldBe(["Email is invalid."]);
        exception.Message.ShouldContain("Name is required.", StringComparison.Ordinal);
        exception.Message.ShouldContain("Email is invalid.", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Ensure_success_preserves_JSON_exception_for_malformed_validation_problem()
    {
        // Arrange
        using var response = ContractValidationProblem.Response("{ not json");

        // Act
        Func<Task> validate = async () => await ContractValidationProblem.Validate(response);
        var exception = await validate.ShouldThrow<ContractValidationException>();

        // Assert
        exception.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        exception.InnerException.ShouldBeOfType<JsonException>();
        exception.ValidationErrors.ShouldBeEmpty();
        exception.Message.ShouldBe("Validation problem response body was malformed.");
    }

    [Fact]
    public async Task Ensure_success_rejects_unsupported_validation_content_without_reading_it()
    {
        // Arrange
        var content = new ContractHttpValidationNotSupportedContent();
        using var response = new HttpResponseMessage(HttpStatusCode.BadRequest)
        {
            Content = content
        };

        // Act
        Func<Task> validate = async () => await ContractValidationProblem.Validate(response);
        var exception = await validate.ShouldThrow<ContractValidationException>();

        // Assert
        exception.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        exception.InnerException.ShouldBeNull();
        exception.ValidationErrors.ShouldBeEmpty();
        exception.Message.ShouldBe("Validation problem response body was not JSON.");
        content.WasRead.ShouldBeFalse();
    }

    [Fact]
    public async Task Ensure_success_throws_validation_exception_when_validation_problem_has_no_errors()
    {
        // Arrange
        using var response = ContractValidationProblem.Response("""
                {
                  "title": "One or more validation errors occurred."
                }
                """);

        // Act
        Func<Task> validate = async () => await ContractValidationProblem.Validate(response);
        var exception = await validate.ShouldThrow<ContractValidationException>();

        // Assert
        exception.ShouldHaveNoErrors("Validation problem response body did not contain errors.");
    }

    [Theory]
    [InlineData("{\"errors\":{\"Name\":null}}")]
    [InlineData("{\"errors\":{\"Name\":[]}}")]
    [InlineData("{\"errors\":{\" \":[\"Name is required.\"]}}")]
    [InlineData("{\"errors\":{\"Name\":[\" \"]}}")]
    [InlineData("{\"errors\":{\"Name\":[\"Valid message\",null]}}")]
    public async Task Ensure_success_rejects_invalid_validation_error_entries(string content)
    {
        // Arrange
        using var response = ContractValidationProblem.Response(content);

        // Act
        Func<Task> validate = async () => await ContractValidationProblem.Validate(response);
        var exception = await validate.ShouldThrow<ContractValidationException>();

        // Assert
        exception.ShouldHaveNoErrors("Validation problem response body was malformed.");
    }

    [Fact]
    [Trait(TestTraitNames.CategoryName, TestTraitValues.SecurityCategory)]
    public async Task Ensure_success_bounds_oversized_validation_content()
    {
        // Arrange
        var oversizedContent = Encoding.UTF8.GetBytes(new string('x', 2 * 1024 * 1024));
        using var responseBody = new TrackingReadStream(oversizedContent);
        var content = new StreamContent(responseBody);
        content.Headers.ContentType = new MediaTypeHeaderValue("application/problem+json");
        using var response = new HttpResponseMessage(HttpStatusCode.BadRequest) { Content = content };

        // Act
        Func<Task> validate = async () => await ContractValidationProblem.Validate(response);
        var exception = await validate.ShouldThrow<ContractValidationException>();

        // Assert
        exception.Message.ShouldBe("Validation problem response body was malformed.");
        exception.ValidationErrors.ShouldBeEmpty();
        responseBody.BytesRead.ShouldBeLessThanOrEqualTo((1024 * 1024) + 1);
        responseBody.IsDisposed.ShouldBeTrue();
    }

    [Fact]
    public async Task Send_returns_generic_malformed_body_message_for_invalid_validation_problem_JSON()
    {
        // Arrange
        using var scenario = HttpOutcomeScenario.Responding(
            HttpStatusCode.BadRequest, "not json alice@example.test", "application/problem+json", HttpOutcomeScenario.Admin);

        // Act
        var outcome = await HttpOutcomeMapper.Send(
            scenario.Client,
            new HttpRequestMessage(HttpMethod.Post, "/documents"),
            HttpStatusCode.Created,
            ContractHttpValidationTestsJsonContext.Default.ContractValidationProblemDto,
            TestContext.Current.CancellationToken);

        // Assert
        outcome.Kind.ShouldBe(HttpOutcomeKind.MalformedBody);
        outcome.Message.ShouldBe("Validation problem response body was malformed.");
        outcome.Message.ShouldNotBeNull();
        outcome.Message.Contains("alice@example.test", StringComparison.Ordinal).ShouldBeFalse();
    }
}
