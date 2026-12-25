using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Routing.Patterns;

namespace SharedKernel.Results.AspNet.Tests.Component;

/// <summary>Tests the typed minimal API responses of failed and successful results.</summary>
public sealed class TypedResultHttpExtensionsTests
{
    [Fact]
    public void A_not_found_result_becomes_a_typed_not_found_problem()
    {
        // Act
        var http = Result.NotFound<int>("The tour does not exist.").ToNotFound();

        // Assert
        http.StatusCode.ShouldBe(StatusCodes.Status404NotFound);
        var problem = http.Value.ShouldNotBeNull();
        problem.Status.ShouldBe(StatusCodes.Status404NotFound);
        problem.Detail.ShouldBe("The tour does not exist.");
        problem.Title.ShouldBe("Not Found");
    }

    [Fact]
    public void A_stale_version_becomes_a_typed_conflict_problem_like_any_conflict()
    {
        // Arrange
        var stale = Result.FromError(new ResultError("Reload and try again.", ResultErrorCodes.ConcurrencyConflict));

        // Act
        var http = stale.ToConflict();

        // Assert
        http.StatusCode.ShouldBe(StatusCodes.Status409Conflict);
        var problem = http.Value.ShouldNotBeNull();
        problem.Detail.ShouldBe("Reload and try again.");
        problem.Title.ShouldBe("Conflict");
    }

    [Fact]
    public void An_invalid_result_becomes_a_validation_problem_with_every_field_message()
    {
        // Arrange
        var errors = new ValidationErrors();
        errors.Add(InvalidField.Required("name", "Name"));
        errors.Add(InvalidField.TooLong("name", 5, "Name"));
        errors.Add(InvalidField.NotDefined("BikeType"));

        // Act
        var http = errors.ToResult<string>().ToValidationProblem();

        // Assert
        http.StatusCode.ShouldBe(StatusCodes.Status400BadRequest);
        http.ProblemDetails.Detail.ShouldBe("Multiple validation errors occurred.");
        http.ProblemDetails.Errors["name"].ShouldBe(["Name is required.", "Name cannot exceed 5 characters."]);
        http.ProblemDetails.Errors["BikeType"].ShouldBe(["BikeType must be a defined selection."]);
    }

    [Fact]
    public void A_result_of_another_status_cannot_take_a_typed_shape()
    {
        // Act
        var notFound = ShouldAssertionExtensions.ShouldThrow<InvalidOperationException>((Func<object?>)(() => Result.Conflict("busy").ToNotFound()));
        var conflict = ShouldAssertionExtensions.ShouldThrow<InvalidOperationException>((Func<object?>)(() => Result.Ok().ToConflict()));
        var invalid = ShouldAssertionExtensions.ShouldThrow<InvalidOperationException>((Func<object?>)(() => default(Result<int>).ToValidationProblem()));

        // Assert
        notFound.Message.ShouldBe("A result with status Conflict cannot become a 404 Not Found response.");
        conflict.Message.ShouldBe("A result with status Ok cannot become a 409 Conflict response.");
        invalid.Message.ShouldBe("A result with status Unknown cannot become a 400 validation problem response.");
    }

    [Fact]
    public void Any_failure_can_become_a_problem_without_a_declared_response_type()
    {
        // Act
        var invalid = Result.Invalid("Bad input.", "color", "Color must be a hex value.").ToProblem();
        var forbidden = Result.Forbidden<int>("Not yours.").ToProblem();

        // Assert
        invalid.StatusCode.ShouldBe(StatusCodes.Status400BadRequest);
        invalid.ProblemDetails.Detail.ShouldBe("Bad input.");
        invalid.ProblemDetails.ShouldBeOfType<HttpValidationProblemDetails>().Errors["color"].ShouldBe(["Color must be a hex value."]);
        forbidden.StatusCode.ShouldBe(StatusCodes.Status403Forbidden);
        forbidden.ProblemDetails.Detail.ShouldBe("Not yours.");
    }

    [Theory]
    [InlineData(ResultStatus.Error, StatusCodes.Status500InternalServerError, ResultHttpExtensions.InternalServerErrorDetail)]
    [InlineData(ResultStatus.CriticalError, StatusCodes.Status500InternalServerError, ResultHttpExtensions.InternalServerErrorDetail)]
    [InlineData(ResultStatus.Unavailable, StatusCodes.Status503ServiceUnavailable, ResultHttpExtensions.ServiceUnavailableDetail)]
    public void A_server_side_failure_never_sends_its_detail_through_a_typed_response(ResultStatus status, int expectedStatusCode, string expectedDetail)
    {
        // Arrange
        var result = HttpResultTestSupport.ValuedFailureWithSecret(status);

        // Act
        var problem = result.ToProblem();
        var mapped = result.ToTypedHttpResult(TypedResults.Ok);

        // Assert
        problem.ShouldBeGenericProblem(expectedStatusCode, expectedDetail);
        mapped.Result.ShouldBeGenericProblem(expectedStatusCode, expectedDetail);
    }

    [Fact]
    public void A_successful_valued_result_takes_the_success_response()
    {
        // Act
        var http = Result.Ok("tour").ToTypedHttpResult(TypedResults.Ok);

        // Assert
        http.Result.ShouldBeOfType<Ok<string>>().Value.ShouldBe("tour");
    }

    [Fact]
    public void A_successful_result_without_a_value_takes_the_success_response()
    {
        // Act
        var http = Result.Ok().ToTypedHttpResult(TypedResults.NoContent);

        // Assert
        http.Result.ShouldBeOfType<NoContent>();
    }

    [Fact]
    public void A_successful_result_cannot_become_a_problem()
    {
        // Act
        var exception = ShouldAssertionExtensions.ShouldThrow<InvalidOperationException>((Func<object?>)(() => Result.Ok().ToProblem()));

        // Assert
        exception.Message.ShouldBe("A result with status Ok cannot become a problem response.");
    }

    [Fact]
    public void A_typed_response_requires_a_success_builder_even_for_a_failure()
    {
        // Act
        var withoutValue = ShouldAssertionExtensions.ShouldThrow<ArgumentNullException>(
            (Func<object?>)(() => Result.NotFound("missing").ToTypedHttpResult<Ok>(null!)));
        var withValue = ShouldAssertionExtensions.ShouldThrow<ArgumentNullException>(
            (Func<object?>)(() => Result.NotFound<string>("missing").ToTypedHttpResult<string, Ok<string>>(null!)));

        // Assert
        withoutValue.ParamName.ShouldBe("success");
        withValue.ParamName.ShouldBe("success");
    }

    [Fact]
    public void The_success_response_is_not_built_for_a_failure()
    {
        // Arrange
        var built = false;

        // Act
        var http = Result.NotFound<string>("missing").ToTypedHttpResult(value =>
        {
            built = true;
            return TypedResults.Ok(value);
        });

        // Assert
        built.ShouldBeFalse();
        http.Result.ShouldBeOfType<NotFound<ProblemDetails>>();
    }

    [Theory]
    [InlineData(ResultStatus.Invalid, typeof(ValidationProblem), StatusCodes.Status400BadRequest)]
    [InlineData(ResultStatus.NotFound, typeof(NotFound<ProblemDetails>), StatusCodes.Status404NotFound)]
    [InlineData(ResultStatus.Conflict, typeof(Conflict<ProblemDetails>), StatusCodes.Status409Conflict)]
    [InlineData(ResultStatus.Unauthorized, typeof(ProblemHttpResult), StatusCodes.Status401Unauthorized)]
    [InlineData(ResultStatus.Forbidden, typeof(ProblemHttpResult), StatusCodes.Status403Forbidden)]
    public void Each_failure_takes_its_typed_response(ResultStatus status, Type expectedType, int expectedStatusCode)
    {
        // Arrange
        var result = status switch
        {
            ResultStatus.Invalid => Result.Invalid("Bad.", "name", "Name is required."),
            ResultStatus.NotFound => Result.NotFound("Missing."),
            ResultStatus.Conflict => Result.Conflict("Busy."),
            ResultStatus.Unauthorized => Result.Unauthorized("Sign in."),
            _ => Result.Forbidden("Not yours."),
        };

        // Act
        var http = result.ToTypedHttpResult(TypedResults.NoContent);

        // Assert
        http.Result.GetType().ShouldBe(expectedType);
        ((IStatusCodeHttpResult)http.Result).StatusCode.ShouldBe(expectedStatusCode);
    }

    [Fact]
    public void An_uninitialized_result_throws_instead_of_becoming_a_response()
    {
        // Act
        var exception = ShouldAssertionExtensions.ShouldThrow<InvalidOperationException>((Func<object?>)(() =>
            default(Result).ToTypedHttpResult(TypedResults.NoContent)));

        // Assert
        exception.Message.ShouldBe("Result status is not initialized.");
    }

    [Fact]
    public async Task A_typed_not_found_writes_a_problem_body()
    {
        // Arrange
        var context = VersionedResultTestSupport.NewContext();
        var http = Result.NotFound("Missing.").ToTypedHttpResult(TypedResults.NoContent);

        // Act
        await http.ExecuteAsync(context);

        // Assert
        context.Response.StatusCode.ShouldBe(StatusCodes.Status404NotFound);
        context.Response.ContentType.ShouldBe("application/problem+json");
        context.Response.Body.Position = 0;
        using var body = await JsonDocument.ParseAsync(context.Response.Body, cancellationToken: TestContext.Current.CancellationToken);
        body.RootElement.GetProperty("detail").GetString().ShouldBe("Missing.");
        body.RootElement.GetProperty("status").GetInt32().ShouldBe(StatusCodes.Status404NotFound);
    }

    [Fact]
    public void The_typed_response_documents_the_success_and_every_client_failure()
    {
        // Arrange
        var builder = new RouteEndpointBuilder(static _ => Task.CompletedTask, RoutePatternFactory.Parse("/tours/{id}"), 0);
        var method = typeof(TypedResultHttpExtensionsTests).GetMethod(nameof(The_typed_response_documents_the_success_and_every_client_failure))!;

        // Act
        TypedResponseMetadata.Populate<Results<Ok<string>, ValidationProblem, NotFound<ProblemDetails>, Conflict<ProblemDetails>, ProblemHttpResult>>(method, builder);

        // Assert
        var statusCodes = builder.Metadata.OfType<IProducesResponseTypeMetadata>().Select(static metadata => metadata.StatusCode).Order().ToArray();
        statusCodes.ShouldBe([StatusCodes.Status200OK, StatusCodes.Status400BadRequest, StatusCodes.Status404NotFound, StatusCodes.Status409Conflict]);
    }
}
