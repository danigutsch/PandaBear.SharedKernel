using System.Diagnostics;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Polly.CircuitBreaker;
using Polly.Timeout;

namespace SharedKernel.HttpClients;

/// <summary>
/// Sends HTTP requests and maps response status, bounded JSON bodies, and transport failures to HTTP outcomes.
/// </summary>
public static class HttpOutcomeMapper
{
    /// <summary>
    /// Identifies the stable activity source used for bounded HTTP outcome telemetry.
    /// </summary>
    public const string ActivitySourceName = "SharedKernel.HttpClients";

    private const string EmptyBodyMessage = "HTTP response body was empty.";
    private const string MalformedBodyMessage = "HTTP response body was malformed.";
    private const string TimedOutMessage = "HTTP request timed out.";
    private const string TransportFailureMessage = "HTTP transport failed.";
    private const string UnsupportedContentTypeMessage = "HTTP response content type was not JSON.";
    private const string UnsupportedStreamContentTypeMessage = "HTTP response content type was not the expected one.";
    private const string ValidationEmptyBodyMessage = "Validation problem response body was empty.";
    private const string ValidationMalformedBodyMessage = "Validation problem response body was malformed.";
    private const string ValidationMissingErrorsMessage = "Validation problem response body did not contain errors.";
    private const string MethodTag = "http.request.method";
    private const string OutcomeKindTag = "sharedkernel.http_client.outcome";
    private const string StatusCodeTag = "http.response.status_code";
    /// <summary>Activity source for outcome mapping spans.</summary>
    internal static readonly ActivitySource OutcomeActivitySource = new(ActivitySourceName);

    /// <summary>
    /// Creates a successful HTTP outcome.
    /// </summary>
    /// <param name="statusCode">The successful HTTP status code.</param>
    /// <param name="location">The response Location header, when present.</param>
    /// <returns>The successful HTTP outcome.</returns>
    public static HttpOutcome Succeeded(HttpStatusCode statusCode, Uri? location)
    {
        return new HttpOutcome
        {
            Kind = HttpOutcomeKind.Succeeded,
            StatusCode = statusCode,
            Location = location
        };
    }

    /// <summary>
    /// Creates a successful materialized HTTP outcome.
    /// </summary>
    /// <typeparam name="TValue">The materialized response contract type.</typeparam>
    /// <param name="statusCode">The successful HTTP status code.</param>
    /// <param name="value">The materialized response value.</param>
    /// <param name="location">The response Location header, when present.</param>
    /// <returns>The successful HTTP outcome.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="value"/> is <see langword="null"/>.</exception>
    public static HttpOutcome<TValue> Succeeded<TValue>(HttpStatusCode statusCode, TValue value, Uri? location = null)
    {
        ArgumentNullException.ThrowIfNull(value);

        return new HttpOutcome<TValue>
        {
            Kind = HttpOutcomeKind.Succeeded,
            StatusCode = statusCode,
            Value = value,
            Location = location
        };
    }

    /// <summary>
    /// Sends an HTTP request and maps its response to an HTTP outcome.
    /// </summary>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="httpClient"/>, <paramref name="request"/>, or <paramref name="validationProblemJson"/> is <see langword="null"/>.</exception>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="ct"/> is canceled while the request is in flight.</exception>
    /// <remarks>
    /// After argument validation, this method owns and disposes <paramref name="request" /> and the received response.
    /// The supplied <paramref name="httpClient" /> remains caller-owned.
    /// The HTTP client timeout covers sending and asynchronous response-body reads. JSON reads are limited to the smaller
    /// of 1 MiB and the client buffer limit, and the read of a problem code from any failure other than a 400 to 64 KiB; when that
    /// read fails or times out, the outcome keeps its status and has no problem code. Caller cancellation is rethrown with its
    /// token; recognized timeout and transport failures become outcomes with fixed diagnostic messages. Exceptions outside the
    /// recognized timeout, transport, or parsing failures propagate.
    /// </remarks>
    /// <param name="httpClient">The HTTP client.</param>
    /// <param name="request">The request whose ownership is transferred to this method.</param>
    /// <param name="successStatusCode">The status code that represents success for this operation.</param>
    /// <param name="validationProblemJson">The source-generated validation problem JSON metadata.</param>
    /// <param name="ct">The token used while sending the request and reading its response body.</param>
    /// <returns>The HTTP outcome.</returns>
    public static async Task<HttpOutcome> Send(
        HttpClient httpClient,
        HttpRequestMessage request,
        HttpStatusCode successStatusCode,
        JsonTypeInfo<ContractValidationProblemDto> validationProblemJson,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(httpClient);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(validationProblemJson);

        using (request)
        using (var activity = StartActivity(request.Method))
        using (var timeoutSource = CreateResponseTimeoutSource(httpClient, ct))
        {
            var requestToken = timeoutSource?.Token ?? ct;
            HttpOutcome outcome;
            try
            {
                using var response = await httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, requestToken).ConfigureAwait(false);
                outcome = await FromResponseCore(
                    response,
                    successStatusCode,
                    validationProblemJson,
                    GetResponseBodyLimit(httpClient),
                    requestToken).ConfigureAwait(false);
                if (HasUnreadProblem(response.StatusCode, successStatusCode))
                {
                    var problemCode = await HttpProblemCode.Read(response.Content, GetResponseBodyLimit(httpClient), ct, requestToken).ConfigureAwait(false);
                    outcome = outcome with { ProblemCode = problemCode };
                }
            }
            catch (OperationCanceledException exception) when (ct.IsCancellationRequested)
            {
                throw new OperationCanceledException(exception.Message, exception, ct);
            }
            catch (Exception exception) when (IsTimeout(exception))
            {
                outcome = Failure(HttpOutcomeKind.TimedOut, TimedOutMessage);
            }
            catch (Exception exception) when (IsTransportFailure(exception))
            {
                outcome = Failure(HttpOutcomeKind.TransportFailure, TransportFailureMessage);
            }

            RecordOutcome(activity, outcome.Kind, outcome.StatusCode);
            return outcome;
        }
    }

    /// <summary>
    /// Sends an HTTP request and maps its materialized JSON response to an HTTP outcome.
    /// </summary>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="httpClient"/>, <paramref name="request"/>, <paramref name="valueJson"/>, or <paramref name="validationProblemJson"/> is <see langword="null"/>.</exception>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="ct"/> is canceled while the request is in flight.</exception>
    /// <remarks>
    /// After argument validation, this method owns and disposes <paramref name="request" /> and the received response.
    /// The supplied <paramref name="httpClient" /> remains caller-owned.
    /// The HTTP client timeout covers sending and asynchronous response-body reads. JSON reads are limited to the smaller
    /// of 1 MiB and the client buffer limit, and the read of a problem code from any failure other than a 400 to 64 KiB; when that
    /// read fails or times out, the outcome keeps its status and has no problem code. Caller cancellation is rethrown with its
    /// token; recognized timeout and transport failures become outcomes with fixed diagnostic messages. Exceptions outside the
    /// recognized timeout, transport, or parsing failures propagate.
    /// </remarks>
    /// <typeparam name="TValue">The materialized response contract type.</typeparam>
    /// <param name="httpClient">The HTTP client.</param>
    /// <param name="request">The request whose ownership is transferred to this method.</param>
    /// <param name="successStatusCode">The status code that represents success for this operation.</param>
    /// <param name="valueJson">The source-generated response JSON metadata.</param>
    /// <param name="validationProblemJson">The source-generated validation problem JSON metadata.</param>
    /// <param name="ct">The token used while sending the request and reading its response body.</param>
    /// <returns>The materialized HTTP outcome.</returns>
    public static async Task<HttpOutcome<TValue>> Send<TValue>(
        HttpClient httpClient,
        HttpRequestMessage request,
        HttpStatusCode successStatusCode,
        JsonTypeInfo<TValue> valueJson,
        JsonTypeInfo<ContractValidationProblemDto> validationProblemJson,
        CancellationToken ct) =>
        await SendCore(httpClient, request, successStatusCode, valueJson, validationProblemJson, validateValue: null, ct).ConfigureAwait(false);

    /// <summary>
    /// Sends an HTTP request and validates a materialized success value before recording the outcome.
    /// </summary>
    /// <exception cref="ArgumentNullException">
    /// The client, request, either JSON metadata argument, or <paramref name="validateValue"/> is null.
    /// </exception>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="ct"/> is canceled while the request is in flight.</exception>
    /// <remarks>
    /// After argument validation, the mapper owns and disposes <paramref name="request"/> and the received response.
    /// The client remains caller-owned. The same bounded JSON and transport rules apply as for the overload without
    /// a predicate. The predicate runs only for a successfully materialized value. Exceptions from it propagate
    /// to the caller.
    /// </remarks>
    /// <typeparam name="TValue">The materialized response contract type.</typeparam>
    /// <param name="httpClient">The HTTP client.</param>
    /// <param name="request">The request whose ownership is transferred to this method.</param>
    /// <param name="successStatusCode">The status code that represents success for this operation.</param>
    /// <param name="valueJson">The source-generated response JSON metadata.</param>
    /// <param name="validationProblemJson">The source-generated validation problem JSON metadata.</param>
    /// <param name="validateValue">The predicate that accepts values satisfying the caller's response contract.</param>
    /// <param name="ct">The token used while sending the request and reading its response body.</param>
    /// <returns>
    /// The materialized HTTP outcome. A rejected value produces a malformed-body outcome with the original status.
    /// </returns>
    public static async Task<HttpOutcome<TValue>> Send<TValue>(
        HttpClient httpClient,
        HttpRequestMessage request,
        HttpStatusCode successStatusCode,
        JsonTypeInfo<TValue> valueJson,
        JsonTypeInfo<ContractValidationProblemDto> validationProblemJson,
        Func<TValue, bool> validateValue,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(validateValue);
        return await SendCore(httpClient, request, successStatusCode, valueJson, validationProblemJson, validateValue, ct).ConfigureAwait(false);
    }

    /// <summary>
    /// Sends an HTTP request and hands the success response, still unread, to the caller, for a download that is streamed rather than
    /// buffered. A failure is mapped as <c>Send</c> maps it, so a 400 keeps its validation errors, a failed response keeps its problem code,
    /// and a 404, 412 and 428 are outcomes of their own.
    /// </summary>
    /// <exception cref="ArgumentNullException">
    /// The client, request, <paramref name="validationProblemJson"/> or <paramref name="takeOwnership"/> is null.
    /// </exception>
    /// <exception cref="InvalidOperationException"><paramref name="takeOwnership"/> returned null.</exception>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="ct"/> is canceled while the request is in flight.</exception>
    /// <remarks>
    /// After argument validation, this method owns and disposes <paramref name="request"/>. On success it hands the response and its body
    /// stream to <paramref name="takeOwnership"/>, which makes the caller, or the value it returns, the owner of both: dispose the value
    /// to release the connection. Every other path disposes the response here, also when <paramref name="takeOwnership"/> throws. The client
    /// timeout covers sending the request and opening the stream, and the same timeout and transport failures become outcomes as for
    /// <c>Send</c>. Reading the stream later is not bound by that timeout, so give the read its own token.
    /// </remarks>
    /// <typeparam name="TValue">The owner of the response and its stream, such as a file that the caller streams on to its own client.</typeparam>
    /// <param name="httpClient">The HTTP client.</param>
    /// <param name="request">The request whose ownership is transferred to this method.</param>
    /// <param name="successStatusCode">The status code that represents success for this operation.</param>
    /// <param name="requiredMediaType">The media type that a success response must have, compared without case; <see langword="null"/> accepts any. Another type is an unsupported content type.</param>
    /// <param name="validationProblemJson">The source-generated validation problem JSON metadata.</param>
    /// <param name="takeOwnership">Builds the owner from the response and its body stream. It must not return null.</param>
    /// <param name="ct">The token used while sending the request and opening the stream.</param>
    /// <returns>The outcome. A success holds the value that <paramref name="takeOwnership"/> built.</returns>
    public static async Task<HttpOutcome<TValue>> SendStream<TValue>(
        HttpClient httpClient,
        HttpRequestMessage request,
        HttpStatusCode successStatusCode,
        string? requiredMediaType,
        JsonTypeInfo<ContractValidationProblemDto> validationProblemJson,
        Func<HttpResponseMessage, Stream, TValue> takeOwnership,
        CancellationToken ct)
        where TValue : class
    {
        ArgumentNullException.ThrowIfNull(httpClient);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(validationProblemJson);
        ArgumentNullException.ThrowIfNull(takeOwnership);

        using (request)
        using (var activity = StartActivity(request.Method))
        using (var timeoutSource = CreateResponseTimeoutSource(httpClient, ct))
        {
            var requestToken = timeoutSource?.Token ?? ct;
            HttpOutcome<TValue> outcome;
            HttpResponseMessage? response = null;
            var handedOver = false;
            try
            {
                response = await httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, requestToken).ConfigureAwait(false);
                if (response.StatusCode == successStatusCode)
                {
                    if (requiredMediaType is not null
                        && !string.Equals(response.Content.Headers.ContentType?.MediaType, requiredMediaType, StringComparison.OrdinalIgnoreCase))
                    {
                        outcome = Status<TValue>(HttpOutcomeKind.UnsupportedContentType, response.StatusCode, UnsupportedStreamContentTypeMessage);
                    }
                    else
                    {
                        var stream = await response.Content.ReadAsStreamAsync(requestToken).ConfigureAwait(false);
                        var value = takeOwnership(response, stream)
                            ?? throw new InvalidOperationException("The response ownership factory returned null.");
                        handedOver = true;
                        outcome = Succeeded(response.StatusCode, value, response.Headers.Location) with
                        {
                            ETag = response.Headers.ETag?.ToString()
                        };
                    }
                }
                else
                {
                    var failed = await FromResponseCore(
                        response,
                        successStatusCode,
                        validationProblemJson,
                        GetResponseBodyLimit(httpClient),
                        requestToken).ConfigureAwait(false);
                    if (HasUnreadProblem(response.StatusCode, successStatusCode))
                    {
                        failed = failed with
                        {
                            ProblemCode = await HttpProblemCode.Read(response.Content, GetResponseBodyLimit(httpClient), ct, requestToken).ConfigureAwait(false)
                        };
                    }

                    outcome = FromOutcome<TValue>(failed);
                }
            }
            catch (OperationCanceledException exception) when (ct.IsCancellationRequested)
            {
                throw new OperationCanceledException(exception.Message, exception, ct);
            }
            catch (Exception exception) when (IsTimeout(exception))
            {
                outcome = Failure<TValue>(HttpOutcomeKind.TimedOut, TimedOutMessage);
            }
            catch (Exception exception) when (IsTransportFailure(exception))
            {
                outcome = Failure<TValue>(HttpOutcomeKind.TransportFailure, TransportFailureMessage);
            }
            finally
            {
                if (!handedOver)
                {
                    response?.Dispose();
                }
            }

            RecordOutcome(activity, outcome.Kind, outcome.StatusCode);
            return outcome;
        }
    }

    private static async Task<HttpOutcome<TValue>> SendCore<TValue>(
        HttpClient httpClient,
        HttpRequestMessage request,
        HttpStatusCode successStatusCode,
        JsonTypeInfo<TValue> valueJson,
        JsonTypeInfo<ContractValidationProblemDto> validationProblemJson,
        Func<TValue, bool>? validateValue,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(httpClient);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(valueJson);
        ArgumentNullException.ThrowIfNull(validationProblemJson);

        using (request)
        using (var activity = StartActivity(request.Method))
        using (var timeoutSource = CreateResponseTimeoutSource(httpClient, ct))
        {
            var requestToken = timeoutSource?.Token ?? ct;
            HttpOutcome<TValue> outcome;
            try
            {
                using var response = await httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, requestToken).ConfigureAwait(false);
                outcome = await FromResponseCore(
                    response,
                    successStatusCode,
                    valueJson,
                    validationProblemJson,
                    GetResponseBodyLimit(httpClient),
                    requestToken).ConfigureAwait(false);
                if (HasUnreadProblem(response.StatusCode, successStatusCode))
                {
                    var problemCode = await HttpProblemCode.Read(response.Content, GetResponseBodyLimit(httpClient), ct, requestToken).ConfigureAwait(false);
                    outcome = outcome with { ProblemCode = problemCode };
                }
            }
            catch (OperationCanceledException exception) when (ct.IsCancellationRequested)
            {
                throw new OperationCanceledException(exception.Message, exception, ct);
            }
            catch (Exception exception) when (IsTimeout(exception))
            {
                outcome = Failure<TValue>(HttpOutcomeKind.TimedOut, TimedOutMessage);
            }
            catch (Exception exception) when (IsTransportFailure(exception))
            {
                outcome = Failure<TValue>(HttpOutcomeKind.TransportFailure, TransportFailureMessage);
            }

            if (validateValue is not null && outcome is { Kind: HttpOutcomeKind.Succeeded, Value: { } value }
                && !validateValue(value))
            {
                outcome = Status<TValue>(HttpOutcomeKind.MalformedBody, successStatusCode, MalformedBodyMessage);
            }

            RecordOutcome(activity, outcome.Kind, outcome.StatusCode);
            return outcome;
        }
    }

    /// <summary>
    /// Creates an HTTP outcome for a status code.
    /// </summary>
    /// <param name="kind">The outcome kind.</param>
    /// <param name="statusCode">The HTTP status code.</param>
    /// <param name="message">An optional caller-supplied diagnostic message; omit sensitive data and direct UI text.</param>
    /// <returns>The HTTP outcome.</returns>
    public static HttpOutcome Status(HttpOutcomeKind kind, HttpStatusCode statusCode, string? message = null)
    {
        return new HttpOutcome
        {
            Kind = kind,
            StatusCode = statusCode,
            Message = message
        };
    }

    /// <summary>
    /// Creates a materialized HTTP outcome for a status code.
    /// </summary>
    /// <typeparam name="TValue">The materialized response contract type.</typeparam>
    /// <param name="kind">The outcome kind.</param>
    /// <param name="statusCode">The HTTP status code.</param>
    /// <param name="message">An optional caller-supplied diagnostic message; omit sensitive data and direct UI text.</param>
    /// <returns>The materialized HTTP outcome.</returns>
    public static HttpOutcome<TValue> Status<TValue>(HttpOutcomeKind kind, HttpStatusCode statusCode, string? message = null)
    {
        return new HttpOutcome<TValue>
        {
            Kind = kind,
            StatusCode = statusCode,
            Message = message
        };
    }

    private static async Task<HttpOutcome> FromResponseCore(
        HttpResponseMessage response,
        HttpStatusCode successStatusCode,
        JsonTypeInfo<ContractValidationProblemDto> validationProblemJson,
        int responseBodyLimit,
        CancellationToken ct)
    {
        if (response.StatusCode == successStatusCode)
        {
            return Succeeded(response.StatusCode, response.Headers.Location);
        }

        if (response.StatusCode == HttpStatusCode.BadRequest)
        {
            return await ReadValidationProblem(response, validationProblemJson, responseBodyLimit, ct).ConfigureAwait(false);
        }

        return Status(MapStatusCode(response.StatusCode), response.StatusCode);
    }

    private static async Task<HttpOutcome<TValue>> FromResponseCore<TValue>(
        HttpResponseMessage response,
        HttpStatusCode successStatusCode,
        JsonTypeInfo<TValue> valueJson,
        JsonTypeInfo<ContractValidationProblemDto> validationProblemJson,
        int responseBodyLimit,
        CancellationToken ct)
    {
        if (response.StatusCode == successStatusCode)
        {
            return await ReadValue(response, valueJson, responseBodyLimit, ct).ConfigureAwait(false);
        }

        if (response.StatusCode == HttpStatusCode.BadRequest)
        {
            var validationOutcome = await ReadValidationProblem(
                response,
                validationProblemJson,
                responseBodyLimit,
                ct).ConfigureAwait(false);
            return FromOutcome<TValue>(validationOutcome);
        }

        return Status<TValue>(MapStatusCode(response.StatusCode), response.StatusCode);
    }

    private static async Task<HttpOutcome<TValue>> ReadValue<TValue>(
        HttpResponseMessage response,
        JsonTypeInfo<TValue> valueJson,
        int responseBodyLimit,
        CancellationToken ct)
    {
        if (response.Content.Headers.ContentLength == 0)
        {
            return Status<TValue>(HttpOutcomeKind.EmptyBody, response.StatusCode, EmptyBodyMessage);
        }

        if (!HttpJsonBody.HasJsonContentType(response.Content))
        {
            return Status<TValue>(HttpOutcomeKind.UnsupportedContentType, response.StatusCode, UnsupportedContentTypeMessage);
        }

        var body = await HttpJsonBody.Read(response.Content, responseBodyLimit, ct).ConfigureAwait(false);
        if (body.TransportFailed)
        {
            return Failure<TValue>(HttpOutcomeKind.TransportFailure, TransportFailureMessage);
        }

        if (body.Malformed)
        {
            return Status<TValue>(HttpOutcomeKind.MalformedBody, response.StatusCode, MalformedBodyMessage);
        }

        if (string.IsNullOrWhiteSpace(body.Content))
        {
            return Status<TValue>(HttpOutcomeKind.EmptyBody, response.StatusCode, EmptyBodyMessage);
        }

        try
        {
            var value = JsonSerializer.Deserialize(body.Content, valueJson);
            return value is null
                ? Status<TValue>(HttpOutcomeKind.MalformedBody, response.StatusCode, MalformedBodyMessage)
                : Succeeded(response.StatusCode, value, response.Headers.Location) with
                {
                    ETag = response.Headers.ETag?.ToString()
                };
        }
        catch (Exception exception) when (exception is JsonException or ArgumentException)
        {
            return Status<TValue>(HttpOutcomeKind.MalformedBody, response.StatusCode, MalformedBodyMessage);
        }
    }

    private static async Task<HttpOutcome> ReadValidationProblem(
        HttpResponseMessage response,
        JsonTypeInfo<ContractValidationProblemDto> validationProblemJson,
        int responseBodyLimit,
        CancellationToken ct)
    {
        if (response.Content.Headers.ContentLength == 0)
        {
            return Status(HttpOutcomeKind.EmptyBody, response.StatusCode, ValidationEmptyBodyMessage);
        }

        if (!HttpJsonBody.HasJsonContentType(response.Content))
        {
            return Status(HttpOutcomeKind.UnsupportedContentType, response.StatusCode, UnsupportedContentTypeMessage);
        }

        var body = await HttpJsonBody.Read(response.Content, responseBodyLimit, ct).ConfigureAwait(false);
        if (body.TransportFailed)
        {
            return Failure(HttpOutcomeKind.TransportFailure, TransportFailureMessage);
        }

        if (body.Malformed)
        {
            return Status(HttpOutcomeKind.MalformedBody, response.StatusCode, ValidationMalformedBodyMessage);
        }

        if (string.IsNullOrWhiteSpace(body.Content))
        {
            return Status(HttpOutcomeKind.EmptyBody, response.StatusCode, ValidationEmptyBodyMessage);
        }

        return ToValidationOutcome(body.Content, response.StatusCode, validationProblemJson) with
        {
            ProblemCode = HttpProblemCode.Parse(body.Content)
        };
    }

    private static HttpOutcome ToValidationOutcome(string body, HttpStatusCode statusCode, JsonTypeInfo<ContractValidationProblemDto> validationProblemJson)
    {
        try
        {
            var problem = JsonSerializer.Deserialize(body, validationProblemJson);
            if (problem?.Errors is null or { Count: 0 })
            {
                return Status(HttpOutcomeKind.MalformedBody, statusCode, ValidationMissingErrorsMessage);
            }

            if (!problem.HasWellFormedErrors())
            {
                return Status(HttpOutcomeKind.MalformedBody, statusCode, ValidationMalformedBodyMessage);
            }

            return new HttpOutcome
            {
                Kind = HttpOutcomeKind.ValidationProblem,
                StatusCode = statusCode,
                ValidationErrors = new Dictionary<string, string[]>(problem.Errors, StringComparer.Ordinal)
            };
        }
        catch (Exception exception) when (exception is JsonException or ArgumentException)
        {
            return Status(HttpOutcomeKind.MalformedBody, statusCode, ValidationMalformedBodyMessage);
        }
    }

    private static HttpOutcome Failure(HttpOutcomeKind kind, string message)
    {
        return new HttpOutcome
        {
            Kind = kind,
            Message = message
        };
    }

    private static HttpOutcome<TValue> Failure<TValue>(HttpOutcomeKind kind, string message)
    {
        return new HttpOutcome<TValue>
        {
            Kind = kind,
            Message = message
        };
    }

    private static HttpOutcome<TValue> FromOutcome<TValue>(HttpOutcome outcome)
    {
        return new HttpOutcome<TValue>
        {
            Kind = outcome.Kind,
            StatusCode = outcome.StatusCode,
            Location = outcome.Location,
            ValidationErrors = outcome.ValidationErrors,
            ProblemCode = outcome.ProblemCode,
            Message = outcome.Message
        };
    }

    private static Activity? StartActivity(HttpMethod method)
    {
        var activity = OutcomeActivitySource.StartActivity("http_client.outcome", ActivityKind.Internal);
        activity?.SetTag(MethodTag, method.Method);
        return activity;
    }

    private static void RecordOutcome(Activity? activity, HttpOutcomeKind kind, HttpStatusCode? statusCode)
    {
        if (statusCode is not null)
        {
            activity?.SetTag(StatusCodeTag, (int)statusCode.Value);
        }

        activity?.SetTag(OutcomeKindTag, OutcomeTagValue(kind));
    }

    /// <summary>Returns the outcome kind as the lowercase snake_case value of the outcome attribute, such as <c>timed_out</c>.</summary>
    /// <param name="kind">The outcome kind.</param>
    /// <returns>The attribute value.</returns>
    internal static string OutcomeTagValue(HttpOutcomeKind kind)
    {
        var name = kind.ToString();
        var value = new StringBuilder(name.Length + 4);
        foreach (var character in name)
        {
            if (char.IsUpper(character) && value.Length > 0)
            {
                value.Append('_');
            }

            value.Append(char.ToLowerInvariant(character));
        }

        return value.ToString();
    }

    /// <summary>The validation outcome of a 400 response has already read its body, and a body of the success status is no problem.</summary>
    private static bool HasUnreadProblem(HttpStatusCode statusCode, HttpStatusCode successStatusCode) =>
        statusCode > HttpStatusCode.BadRequest && statusCode != successStatusCode;

    private static int GetResponseBodyLimit(HttpClient httpClient)
    {
        return (int)Math.Min(httpClient.MaxResponseContentBufferSize, HttpJsonBody.MaximumBytes);
    }

    private static CancellationTokenSource? CreateResponseTimeoutSource(HttpClient httpClient, CancellationToken ct)
    {
        if (httpClient.Timeout == Timeout.InfiniteTimeSpan)
        {
            return null;
        }

        var timeoutSource = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeoutSource.CancelAfter(httpClient.Timeout);
        return timeoutSource;
    }

    private static bool IsTimeout(Exception exception)
    {
        return exception is OperationCanceledException or TimeoutException or TimeoutRejectedException;
    }

    private static bool IsTransportFailure(Exception exception)
    {
        return exception is HttpRequestException or BrokenCircuitException;
    }

    private static HttpOutcomeKind MapStatusCode(HttpStatusCode statusCode)
    {
        return statusCode switch
        {
            HttpStatusCode.NotFound => HttpOutcomeKind.NotFound,
            HttpStatusCode.Unauthorized => HttpOutcomeKind.Unauthorized,
            HttpStatusCode.Forbidden => HttpOutcomeKind.Forbidden,
            HttpStatusCode.Conflict => HttpOutcomeKind.Conflict,
            HttpStatusCode.PreconditionFailed => HttpOutcomeKind.PreconditionFailed,
            HttpStatusCode.PreconditionRequired => HttpOutcomeKind.PreconditionRequired,
            _ => HttpOutcomeKind.UnexpectedStatus
        };
    }
}
