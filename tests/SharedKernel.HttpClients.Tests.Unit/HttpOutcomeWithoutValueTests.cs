using System.Net;

namespace SharedKernel.HttpClients.Tests.Unit;

/// <summary>Tests that an outcome can drop its value and keep everything else that the response said.</summary>
public sealed class HttpOutcomeWithoutValueTests
{
    [Fact]
    public void A_successful_outcome_keeps_its_kind_status_and_location()
    {
        // Arrange
        var location = new Uri("/things/7", UriKind.Relative);
        var outcome = HttpOutcomeMapper.Succeeded(HttpStatusCode.Created, "stored", location) with { ETag = "\"1\"" };

        // Act
        var withoutValue = outcome.WithoutValue();

        // Assert
        withoutValue.ShouldBe(HttpOutcomeMapper.Succeeded(HttpStatusCode.Created, location));
    }

    [Fact]
    public void A_failed_outcome_keeps_its_errors_problem_code_and_message()
    {
        // Arrange
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal) { ["name"] = ["Name is required."] };
        var outcome = new HttpOutcome<string>
        {
            Kind = HttpOutcomeKind.ValidationProblem,
            StatusCode = HttpStatusCode.BadRequest,
            ValidationErrors = errors,
            ProblemCode = "invalid",
            Message = "Rejected.",
        };

        // Act
        var withoutValue = outcome.WithoutValue();

        // Assert
        withoutValue.ShouldBe(new HttpOutcome
        {
            Kind = HttpOutcomeKind.ValidationProblem,
            StatusCode = HttpStatusCode.BadRequest,
            ValidationErrors = errors,
            ProblemCode = "invalid",
            Message = "Rejected.",
        });
    }
}
