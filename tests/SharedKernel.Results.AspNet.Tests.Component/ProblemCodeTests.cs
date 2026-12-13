using Microsoft.AspNetCore.Http;
using SharedKernel.HttpCaching.AspNetCore;

namespace SharedKernel.Results.AspNet.Tests.Component;

/// <summary>Tests that the body of a client failure carries the error code, and that a server-side failure does not.</summary>
public sealed class ProblemCodeTests
{
    /// <summary>Gets one result per client failure with the status and the code of its body.</summary>
    public static TheoryData<Result, int, string> ClientFailures => new()
    {
        { Result.Conflict("It exists.", "already_created"), StatusCodes.Status409Conflict, "already_created" },
        { Result.FromError(Result.Conflict("It exists.", "already_created").ErrorDetails!), StatusCodes.Status409Conflict, "already_created" },
        { Result.Conflict("Busy."), StatusCodes.Status409Conflict, ResultErrorCodes.Conflict },
        { Result.FromError(new ResultError("Reload.", ResultErrorCodes.ConcurrencyConflict)), StatusCodes.Status409Conflict, ResultErrorCodes.ConcurrencyConflict },
        { Result.NotFound("Missing."), StatusCodes.Status404NotFound, ResultErrorCodes.NotFound },
        { Result.Invalid("Bad.", "name", "Name is required."), StatusCodes.Status400BadRequest, ResultErrorCodes.Invalid },
        { Result.Unauthorized("Sign in."), StatusCodes.Status401Unauthorized, ResultErrorCodes.Unauthorized },
        { Result.Forbidden("Not yours."), StatusCodes.Status403Forbidden, ResultErrorCodes.Forbidden },
    };

    [Theory]
    [MemberData(nameof(ClientFailures), DisableDiscoveryEnumeration = true)]
    public async Task A_client_failure_writes_its_code(Result result, int expectedStatusCode, string expectedCode)
    {
        // Arrange
        var untyped = VersionedResultTestSupport.NewContext();
        var typed = VersionedResultTestSupport.NewContext();

        // Act
        await result.ToHttpResult().ExecuteAsync(untyped);
        await result.ToTypedHttpResult(TypedResults.NoContent).ExecuteAsync(typed);
        using var untypedBody = await HttpResultTestSupport.ReadBody(untyped, TestContext.Current.CancellationToken);
        using var typedBody = await HttpResultTestSupport.ReadBody(typed, TestContext.Current.CancellationToken);

        // Assert
        untyped.Response.StatusCode.ShouldBe(expectedStatusCode);
        typed.Response.StatusCode.ShouldBe(expectedStatusCode);
        untypedBody.RootElement.GetProperty("code").GetString().ShouldBe(expectedCode);
        typedBody.RootElement.GetProperty("code").GetString().ShouldBe(expectedCode);
        typedBody.RootElement.GetProperty("detail").GetString().ShouldBe(result.ErrorDetails!.Detail);
    }

    [Theory]
    [InlineData(ResultStatus.Error)]
    [InlineData(ResultStatus.CriticalError)]
    [InlineData(ResultStatus.Unavailable)]
    public async Task A_server_side_failure_writes_no_code(ResultStatus status)
    {
        // Arrange
        var context = VersionedResultTestSupport.NewContext();

        // Act
        await HttpResultTestSupport.FailureWithSecret(status).ToHttpResult().ExecuteAsync(context);
        using var body = await HttpResultTestSupport.ReadBody(context, TestContext.Current.CancellationToken);

        // Assert
        body.RootElement.TryGetProperty("code", out _).ShouldBeFalse();
    }

    [Fact]
    public void A_failed_precondition_carries_its_code_in_the_same_member()
    {
        // Act
        var failed = PreconditionProblems.Failed();

        // Assert
        failed.ProblemDetails.Extensions[ResultHttpExtensions.ProblemCodeMember].ShouldBe(PreconditionProblems.FailedCode);
    }
}
