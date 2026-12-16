using System.Net;
using System.Text.Json.Serialization.Metadata;

namespace SharedKernel.HttpClients;

/// <summary>Sends a request and hands the success response, still unread, to the caller.</summary>
internal static class StreamedOutcome
{
    private const string UnsupportedStreamContentTypeMessage = "HTTP response content type was not the expected one.";

    /// <summary>Implements <see cref="HttpOutcomeMapper.SendStream{TValue}"/>; the caller has validated the arguments.</summary>
    /// <exception cref="OperationCanceledException"><paramref name="ct"/> is cancelled while the request is in flight.</exception>
    /// <exception cref="InvalidOperationException"><paramref name="takeOwnership"/> returned null.</exception>
    internal static async Task<HttpOutcome<TValue>> Send<TValue>(
        HttpClient httpClient,
        HttpRequestMessage request,
        HttpStatusCode successStatusCode,
        string? requiredMediaType,
        JsonTypeInfo<ContractValidationProblemDto> validationProblemJson,
        Func<HttpResponseMessage, Stream, TValue> takeOwnership,
        CancellationToken ct)
        where TValue : class
    {
        using (request)
        using (var activity = HttpOutcomeMapper.StartActivity(request.Method))
        using (var timeoutSource = HttpTransportFailures.CreateResponseTimeoutSource(httpClient, ct))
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
                    (outcome, handedOver) = await ReadSuccess(response, requiredMediaType, takeOwnership, requestToken).ConfigureAwait(false);
                }
                else
                {
                    outcome = await MapFailure<TValue>(httpClient, response, successStatusCode, validationProblemJson, ct, requestToken).ConfigureAwait(false);
                }
            }
            catch (OperationCanceledException exception) when (ct.IsCancellationRequested)
            {
                throw new OperationCanceledException(exception.Message, exception, ct);
            }
            catch (Exception exception) when (HttpTransportFailures.IsTimeout(exception))
            {
                outcome = HttpOutcomeMapper.Failure<TValue>(HttpOutcomeKind.TimedOut, HttpOutcomeMapper.TimedOutMessage);
            }
            catch (Exception exception) when (HttpTransportFailures.IsTransportFailure(exception))
            {
                outcome = HttpOutcomeMapper.Failure<TValue>(HttpOutcomeKind.TransportFailure, HttpOutcomeMapper.TransportFailureMessage);
            }
            finally
            {
                if (!handedOver)
                {
                    response?.Dispose();
                }
            }

            HttpOutcomeMapper.RecordOutcome(activity, outcome.Kind, outcome.StatusCode);
            return outcome;
        }
    }

    private static async Task<(HttpOutcome<TValue> Outcome, bool HandedOver)> ReadSuccess<TValue>(
        HttpResponseMessage response,
        string? requiredMediaType,
        Func<HttpResponseMessage, Stream, TValue> takeOwnership,
        CancellationToken requestToken)
        where TValue : class
    {
        if (requiredMediaType is not null
            && !string.Equals(response.Content.Headers.ContentType?.MediaType, requiredMediaType, StringComparison.OrdinalIgnoreCase))
        {
            return (HttpOutcomeMapper.Status<TValue>(HttpOutcomeKind.UnsupportedContentType, response.StatusCode, UnsupportedStreamContentTypeMessage), false);
        }

        var stream = await response.Content.ReadAsStreamAsync(requestToken).ConfigureAwait(false);
        var value = takeOwnership(response, stream)
            ?? throw new InvalidOperationException("The response ownership factory returned null.");
        var outcome = HttpOutcomeMapper.Succeeded(response.StatusCode, value, response.Headers.Location) with
        {
            ETag = response.Headers.ETag?.ToString()
        };
        return (outcome, true);
    }

    private static async Task<HttpOutcome<TValue>> MapFailure<TValue>(
        HttpClient httpClient,
        HttpResponseMessage response,
        HttpStatusCode successStatusCode,
        JsonTypeInfo<ContractValidationProblemDto> validationProblemJson,
        CancellationToken ct,
        CancellationToken requestToken)
    {
        var limit = HttpTransportFailures.GetResponseBodyLimit(httpClient);
        var failed = await HttpOutcomeMapper.FromResponseCore(response, successStatusCode, validationProblemJson, limit, requestToken).ConfigureAwait(false);
        if (HttpOutcomeMapper.HasUnreadProblem(response.StatusCode, successStatusCode))
        {
            failed = failed with
            {
                ProblemCode = await HttpProblemCode.Read(response.Content, limit, ct, requestToken).ConfigureAwait(false)
            };
        }

        return HttpOutcomeMapper.FromOutcome<TValue>(failed);
    }
}
