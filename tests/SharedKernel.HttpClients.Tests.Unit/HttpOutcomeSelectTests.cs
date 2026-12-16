using System.Net;

namespace SharedKernel.HttpClients.Tests.Unit;

/// <summary>Tests that an outcome can convert its value and keep everything else that the response said.</summary>
public sealed class HttpOutcomeSelectTests
{
    [Fact]
    public void A_successful_outcome_converts_its_value_and_keeps_its_tag_status_and_location()
    {
        // Arrange
        var location = new Uri("/things/7", UriKind.Relative);
        var outcome = HttpOutcomeMapper.Succeeded(HttpStatusCode.Created, "seven", location) with { ETag = "\"1\"" };

        // Act
        var converted = outcome.Select(value => value.Length);

        // Assert
        converted.Kind.ShouldBe(HttpOutcomeKind.Succeeded);
        converted.Value.ShouldBe(5);
        converted.ETag.ShouldBe("\"1\"");
        converted.StatusCode.ShouldBe(HttpStatusCode.Created);
        converted.Location.ShouldBe(location);
    }

    [Fact]
    public void A_failed_outcome_keeps_its_errors_problem_code_and_message_and_is_not_converted()
    {
        // Arrange
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal) { ["name"] = ["Required."] };
        var outcome = new HttpOutcome<string>
        {
            Kind = HttpOutcomeKind.ValidationProblem,
            StatusCode = HttpStatusCode.BadRequest,
            ValidationErrors = errors,
            ProblemCode = "invalid",
            Message = "Rejected.",
        };
        var converted = false;

        // Act
        var result = outcome.Select(value =>
        {
            converted = true;
            return value.Length;
        });

        // Assert
        converted.ShouldBeFalse();
        result.Kind.ShouldBe(HttpOutcomeKind.ValidationProblem);
        result.Value.ShouldBe(0);
        result.ValidationErrors.ShouldBeSameAs(errors);
        result.ProblemCode.ShouldBe("invalid");
        result.Message.ShouldBe("Rejected.");
    }

    [Fact]
    public void A_conversion_must_be_given_and_must_not_return_null()
    {
        // Arrange
        var outcome = HttpOutcomeMapper.Succeeded(HttpStatusCode.OK, "x");

        // Act
        var none = () => outcome.Select<string>(null!);
        var nothing = () => outcome.Select<string>(_ => null!);

        // Assert
        none.ShouldThrow<ArgumentNullException>();
        nothing.ShouldThrow<ArgumentNullException>();
    }
}
