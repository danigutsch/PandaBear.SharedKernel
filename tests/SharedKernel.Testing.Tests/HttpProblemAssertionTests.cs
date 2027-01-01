using System.Net;
using System.Text;
using SharedKernel.Testing.Http;

namespace SharedKernel.Testing.Tests;

/// <summary>Tests the HTTP problem-details assertions that check status, detail, code, and validation errors of a response body.</summary>
[TestScope(TestScope.Unit)]
public sealed class HttpProblemAssertionTests
{
    [Fact]
    public async Task Validation_problem_checks_status_detail_code_and_exact_fields()
    {
        // Arrange
        using var response = new HttpResponseMessage(HttpStatusCode.BadRequest)
        {
            Content = new StringContent("""{"status":400,"detail":"invalid id","code":"invalid","errors":{"Id":["required"]}}""", Encoding.UTF8, "application/problem+json")
        };

        // Act
        var problem = await response.ShouldBeValidationProblem("invalid id", "invalid", TestContext.Current.CancellationToken);

        // Assert
        problem.ShouldHaveValidationErrors(new Dictionary<string, string[]> { ["Id"] = ["required"] });

        ShouldAssertionExtensions.ShouldThrow<Xunit.Sdk.EqualException>(() => problem.ShouldHaveValidationError("Id", "other"));

        ShouldAssertionExtensions.ShouldThrow<Xunit.Sdk.EqualException>(() => problem.ShouldHaveValidationErrors(new Dictionary<string, string[]>()));
    }

    [Theory]
    [InlineData(200, "application/problem+json", "{\"status\":400,\"errors\":{\"Id\":[\"required\"]}}")]
    [InlineData(400, "application/json", "{\"status\":400,\"errors\":{\"Id\":[\"required\"]}}")]
    [InlineData(400, "application/problem+json", "{\"status\":422,\"errors\":{\"Id\":[\"required\"]}}")]
    public async Task Validation_problem_rejects_inconsistent_status_or_media_type(int status, string mediaType, string json)
    {
        // Arrange
        using var response = new HttpResponseMessage((HttpStatusCode)status) { Content = new StringContent(json, Encoding.UTF8, mediaType) };

        // Act, Assert
        await ShouldAssertionExtensions.ShouldThrow<Xunit.Sdk.EqualException>(async () => await response.ShouldBeValidationProblem(ct: TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("{\"Id\":[]}")]
    [InlineData("{\"Id\":[\" \" ]}")]
    public async Task Validation_problem_rejects_empty_fields_or_messages(string errors)
    {
        // Arrange
        using var response = new HttpResponseMessage(HttpStatusCode.BadRequest)
        {
            Content = new StringContent("{\"status\":400,\"errors\":" + errors + "}", Encoding.UTF8, "application/problem+json")
        };

        // Act, Assert
        await ShouldAssertionExtensions.ShouldThrowAssignableTo<Xunit.Sdk.XunitException>(async () => await response.ShouldBeValidationProblem(ct: TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Problem_assertion_checks_code_and_preserves_response_ownership()
    {
        // Arrange
        using var response = new HttpResponseMessage(HttpStatusCode.NotFound)
        {
            Content = new StringContent("""{"status":404,"detail":"missing","code":"not_found"}""", Encoding.UTF8, "application/problem+json")
        };

        // Act
        await ShouldAssertionExtensions.ShouldThrow<Xunit.Sdk.EqualException>(async () => await response.ShouldBeProblem(HttpStatusCode.NotFound, expectedCode: "wrong", ct: TestContext.Current.CancellationToken));
        var problem = await response.ShouldBeProblem(HttpStatusCode.NotFound, "missing", "not_found", TestContext.Current.CancellationToken);
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        // Assert
        problem.GetProperty("code").GetString().ShouldBe("not_found");
        body.ShouldContain("missing", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Problem_assertion_rejects_missing_code_and_cancelled_reads()
    {
        // Arrange
        using var response = new HttpResponseMessage(HttpStatusCode.BadRequest)
        {
            Content = new StringContent("""{"status":400,"detail":"invalid id","errors":{"Id":["required"]}}""", Encoding.UTF8, "application/problem+json")
        };

        // Act
        var failure = await ShouldAssertionExtensions.ShouldThrow<Xunit.Sdk.TrueException>(async () => await response.ShouldBeValidationProblem(expectedCode: "invalid", ct: TestContext.Current.CancellationToken));
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        await ShouldAssertionExtensions.ShouldThrow<OperationCanceledException>(async () => await response.ShouldBeValidationProblem(ct: cancellation.Token));

        // Assert
        failure.Message.ShouldContain("code", StringComparison.Ordinal);
    }

}
