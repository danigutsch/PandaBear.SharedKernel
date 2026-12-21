namespace SharedKernel.Results.Tests.Unit;

/// <summary>Assertions on the outcome of a result, named for what the test expects.</summary>
internal static class ResultShouldExtensions
{
    /// <summary>Verifies that the result succeeded and carries the expected value.</summary>
    /// <typeparam name="T">The value type.</typeparam>
    /// <param name="result">The result to check.</param>
    /// <param name="expected">The value the result must carry.</param>
    public static void ShouldBeSuccessWith<T>(this Result<T> result, T expected)
        where T : notnull
    {
        result.IsSuccess.ShouldBeTrue();
        result.Value.ShouldBe(expected);
    }

    /// <summary>Verifies that the result failed with the expected detail.</summary>
    /// <typeparam name="T">The value type.</typeparam>
    /// <param name="result">The result to check.</param>
    /// <param name="expectedDetail">The detail the error must carry.</param>
    public static void ShouldBeFailureWith<T>(this Result<T> result, string expectedDetail)
        where T : notnull
    {
        result.IsFailure.ShouldBeTrue();
        result.TryGetError(out var error).ShouldBeTrue();
        _ = error.ShouldNotBeNull();
        error.Detail.ShouldBe(expectedDetail);
    }

    /// <summary>Verifies that the result failed with exactly the expected error.</summary>
    /// <typeparam name="T">The value type.</typeparam>
    /// <param name="result">The result to check.</param>
    /// <param name="expectedError">The error the result must carry.</param>
    public static void ShouldBeFailureWith<T>(this Result<T> result, ResultError expectedError)
        where T : notnull
    {
        result.IsFailure.ShouldBeTrue();
        result.TryGetError(out var error).ShouldBeTrue();
        _ = error.ShouldNotBeNull();
        error.ShouldBe(expectedError);
    }

    /// <summary>Verifies that the result is invalid and reports the expected messages for one field.</summary>
    /// <typeparam name="T">The value type.</typeparam>
    /// <param name="result">The result to check.</param>
    /// <param name="field">The field the messages belong to.</param>
    /// <param name="messages">The messages the field must report.</param>
    public static void ShouldBeInvalidWith<T>(this Result<T> result, string field, params string[] messages)
        where T : notnull
    {
        result.IsFailure.ShouldBeTrue();
        result.Status.ShouldBe(ResultStatus.Invalid);
        result.TryGetError(out var error).ShouldBeTrue();
        _ = error.ShouldNotBeNull();
        error.ValidationErrors.ShouldNotBeNull();
        error.ValidationErrors[field].ShouldBe(messages);
    }

    /// <summary>Verifies that the result failed with the expected detail.</summary>
    /// <param name="result">The result to check.</param>
    /// <param name="expectedDetail">The detail the error must carry.</param>
    public static void ShouldBeFailureWith(this Result result, string expectedDetail)
    {
        result.IsFailure.ShouldBeTrue();
        result.TryGetError(out var error).ShouldBeTrue();
        _ = error.ShouldNotBeNull();
        error.Detail.ShouldBe(expectedDetail);
    }

    /// <summary>Verifies that a call threw an <see cref="ArgumentException"/> (or a subtype) for the named parameter.</summary>
    /// <param name="exception">The exception the call threw, or <see langword="null"/> when it did not throw.</param>
    /// <param name="paramName">The parameter the exception must name.</param>
    public static void ShouldBeArgumentExceptionFor(this Exception? exception, string paramName)
    {
        exception.ShouldNotBeNull();
        var argumentException = exception.ShouldBeAssignableTo<ArgumentException>();
        argumentException.ParamName.ShouldBe(paramName);
    }

    /// <summary>Verifies that Ensure rejected an invalid error that carries no validation details, naming the <c>error</c> parameter.</summary>
    /// <param name="exception">The exception Ensure threw.</param>
    public static void ShouldRejectInvalidErrorWithoutValidationDetails(this ArgumentException exception)
    {
        exception.Message.ShouldContain("Validation errors must include field details.", StringComparison.Ordinal);
        exception.ParamName.ShouldBe("error");
    }

    /// <summary>Verifies that a converted result is a failure with the expected status, error code and detail.</summary>
    /// <typeparam name="TResult">The result type.</typeparam>
    /// <param name="result">The converted result.</param>
    /// <param name="expectedStatus">The status the result must carry.</param>
    /// <param name="expectedCode">The code the error must carry.</param>
    /// <param name="expectedDetail">The detail the error must carry.</param>
    public static void ShouldBeFailureOf<TResult>(this TResult result, ResultStatus expectedStatus, string expectedCode, string expectedDetail)
        where TResult : IResultLike<TResult>
    {
        result.Status.ShouldBe(expectedStatus);
        var error = result.ErrorDetails;
        error.ShouldNotBeNull();
        error.Code.ShouldBe(expectedCode);
        error.Detail.ShouldBe(expectedDetail);
    }

    /// <summary>Verifies that a result built through the contract is invalid and reports one message for the field.</summary>
    /// <typeparam name="TResult">The result type.</typeparam>
    /// <param name="result">The result to check.</param>
    /// <param name="field">The field the message belongs to.</param>
    /// <param name="message">The message the field must report.</param>
    public static void ShouldReportInvalidField<TResult>(this TResult result, string field, string message)
        where TResult : IResultLike<TResult>
    {
        result.Status.ShouldBe(ResultStatus.Invalid);
        result.TryGetError(out var error).ShouldBeTrue();
        error!.ValidationErrors![field].ShouldBe([message]);
    }
}
