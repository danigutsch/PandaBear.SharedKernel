using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace SharedKernel.Results.AspNet;

/// <summary>
/// Converts results to typed minimal API responses, whose types declare the endpoint's responses for OpenAPI.
/// </summary>
/// <remarks>
/// Every failure body is the one <see cref="ResultHttpExtensions.ToHttpResult(Result)"/> sends: field messages for an invalid result, the
/// result's detail for other client failures, and a fixed detail for a server-side failure (HTTP 5xx). The body of a client failure carries
/// the <see cref="ResultError.Code"/> in the member <see cref="ResultHttpExtensions.ProblemCodeMember"/>; a server-side failure carries no code.
/// </remarks>
public static class TypedResultHttpExtensions
{
    private const string UninitializedResultMessage = "Result status is not initialized.";

    /// <summary>Converts an invalid result to a 400 validation problem with its field messages and detail.</summary>
    /// <typeparam name="TResult"><see cref="Result"/> or <see cref="Result{T}"/>.</typeparam>
    /// <param name="result">The invalid result.</param>
    /// <returns>The validation problem.</returns>
    /// <exception cref="InvalidOperationException">The result is not <see cref="ResultStatus.Invalid"/>.</exception>
    public static ValidationProblem ToValidationProblem<TResult>(this TResult result)
        where TResult : struct, IResultLike<TResult>
    {
        var error = RequireFailure(result, ResultStatus.Invalid, "400 validation problem");
        return TypedResults.ValidationProblem(FieldMessages(error), error.Detail, extensions: CodeOf(error));
    }

    /// <summary>Converts a not-found result to a 404 response whose body is a problem with the result's detail.</summary>
    /// <typeparam name="TResult"><see cref="Result"/> or <see cref="Result{T}"/>.</typeparam>
    /// <param name="result">The not-found result.</param>
    /// <returns>The 404 response.</returns>
    /// <exception cref="InvalidOperationException">The result is not <see cref="ResultStatus.NotFound"/>.</exception>
    public static NotFound<ProblemDetails> ToNotFound<TResult>(this TResult result)
        where TResult : struct, IResultLike<TResult>
    {
        var error = RequireFailure(result, ResultStatus.NotFound, "404 Not Found");
        return TypedResults.NotFound(ClientProblem(StatusCodes.Status404NotFound, error));
    }

    /// <summary>
    /// Converts a conflict result, including a stale version (<see cref="ResultErrorCodes.ConcurrencyConflict"/>), to a 409 response whose
    /// body is a problem with the result's detail and code.
    /// </summary>
    /// <typeparam name="TResult"><see cref="Result"/> or <see cref="Result{T}"/>.</typeparam>
    /// <param name="result">The conflict result.</param>
    /// <returns>The 409 response.</returns>
    /// <exception cref="InvalidOperationException">The result is not <see cref="ResultStatus.Conflict"/>.</exception>
    public static Conflict<ProblemDetails> ToConflict<TResult>(this TResult result)
        where TResult : struct, IResultLike<TResult>
    {
        var error = RequireFailure(result, ResultStatus.Conflict, "409 Conflict");
        return TypedResults.Conflict(ClientProblem(StatusCodes.Status409Conflict, error));
    }

    /// <summary>
    /// Converts any failure to a problem response with its mapped status code. It declares no response type, so use it where the endpoint
    /// does not publish the failure, or for statuses without a typed shape (401, 403 and 5xx).
    /// </summary>
    /// <typeparam name="TResult"><see cref="Result"/> or <see cref="Result{T}"/>.</typeparam>
    /// <param name="result">The failed result.</param>
    /// <returns>The problem response; an invalid result carries its field messages.</returns>
    /// <exception cref="InvalidOperationException">The result is successful or not initialized.</exception>
    public static ProblemHttpResult ToProblem<TResult>(this TResult result)
        where TResult : struct, IResultLike<TResult>
    {
        if (!result.TryGetError(out var error))
        {
            throw new InvalidOperationException(result.IsSuccess
                ? $"A result with status {result.Status} cannot become a problem response."
                : UninitializedResultMessage);
        }

        if (result.Status == ResultStatus.Invalid)
        {
            return TypedResults.Problem(new HttpValidationProblemDetails(FieldMessages(error))
            {
                Detail = error.Detail,
                Status = StatusCodes.Status400BadRequest,
                Extensions = CodeOf(error),
            });
        }

        var statusCode = result.Status.ToHttpStatusCode();
        return TypedResults.Problem(
            detail: ResultHttpExtensions.PublicDetail(statusCode, error.Detail),
            statusCode: statusCode,
            extensions: statusCode < StatusCodes.Status500InternalServerError ? CodeOf(error) : null);
    }

    /// <summary>
    /// Converts a result to the success response from <paramref name="success"/>, or to the typed failure: 400 validation problem,
    /// 404 or 409 problem, or a problem response for any other failure.
    /// </summary>
    /// <typeparam name="TSuccess">The success response, such as <see cref="NoContent"/>.</typeparam>
    /// <param name="result">The result.</param>
    /// <param name="success">Builds the success response; it runs only for a successful result.</param>
    /// <returns>The typed response.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="success"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The result is not initialized.</exception>
    public static Results<TSuccess, ValidationProblem, NotFound<ProblemDetails>, Conflict<ProblemDetails>, ProblemHttpResult> ToTypedHttpResult<TSuccess>(
        this Result result,
        Func<TSuccess> success)
        where TSuccess : IResult
    {
        ArgumentNullException.ThrowIfNull(success);
        return result.IsSuccess ? success() : Failure<TSuccess, Result>(result);
    }

    /// <summary>
    /// Converts a result to the success response that <paramref name="success"/> builds from the value, or to the typed failure:
    /// 400 validation problem, 404 or 409 problem, or a problem response for any other failure.
    /// </summary>
    /// <typeparam name="T">The value type.</typeparam>
    /// <typeparam name="TSuccess">The success response, such as <see cref="Ok{TValue}"/>.</typeparam>
    /// <param name="result">The result.</param>
    /// <param name="success">Builds the success response from the value; it runs only for a successful result.</param>
    /// <returns>The typed response.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="success"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The result is not initialized.</exception>
    public static Results<TSuccess, ValidationProblem, NotFound<ProblemDetails>, Conflict<ProblemDetails>, ProblemHttpResult> ToTypedHttpResult<T, TSuccess>(
        this Result<T> result,
        Func<T, TSuccess> success)
        where T : notnull
        where TSuccess : IResult
    {
        ArgumentNullException.ThrowIfNull(success);
        return result.IsSuccess ? success(result.Value) : Failure<TSuccess, Result<T>>(result);
    }

    private static Results<TSuccess, ValidationProblem, NotFound<ProblemDetails>, Conflict<ProblemDetails>, ProblemHttpResult> Failure<TSuccess, TResult>(TResult result)
        where TSuccess : IResult
        where TResult : struct, IResultLike<TResult> => result.Status switch
        {
            ResultStatus.Invalid => result.ToValidationProblem(),
            ResultStatus.NotFound => result.ToNotFound(),
            ResultStatus.Conflict => result.ToConflict(),
            _ => result.ToProblem(),
        };

    private static ResultError RequireFailure<TResult>(TResult result, ResultStatus status, string response)
        where TResult : struct, IResultLike<TResult>
    {
        if (result.Status != status || !result.TryGetError(out var error))
        {
            throw new InvalidOperationException($"A result with status {result.Status} cannot become a {response} response.");
        }

        return error;
    }

    private static ProblemDetails ClientProblem(int statusCode, ResultError error) =>
        TypedResults.Problem(detail: error.Detail, statusCode: statusCode, extensions: CodeOf(error)).ProblemDetails;

    private static Dictionary<string, object?> CodeOf(ResultError error) =>
        new(StringComparer.Ordinal) { [ResultHttpExtensions.ProblemCodeMember] = error.Code };

    private static Dictionary<string, string[]> FieldMessages(ResultError error)
    {
        var fields = new Dictionary<string, string[]>(StringComparer.Ordinal);
        foreach (var (field, messages) in error.ValidationErrors ?? new Dictionary<string, IReadOnlyList<string>>())
        {
            fields[field] = [.. messages];
        }

        return fields;
    }
}
