using System.Net;
using System.Text.Json.Serialization.Metadata;
using SharedKernel.Results;

namespace SharedKernel.HttpClients;

/// <summary>Sends create requests whose record has an identifier that the caller chose.</summary>
public static class CreateRequests
{
    /// <summary>
    /// Sends the create. When the API reports <see cref="ResultErrorCodes.AlreadyCreated"/>, the record already exists and the
    /// outcome carries the location of that record, so the caller loads it instead of creating it again.
    /// </summary>
    /// <param name="httpClient">The HTTP client of the API.</param>
    /// <param name="request">The create request, sent to the collection of the record. This method disposes it.</param>
    /// <param name="id">The identifier that the caller chose; the location of an existing record is the collection address and this identifier.</param>
    /// <param name="validationProblemJson">The source-generated validation problem JSON metadata.</param>
    /// <param name="ct">The token used while sending the request and reading its response body.</param>
    /// <returns>The outcome of <see cref="HttpOutcomeMapper.Send(HttpClient, HttpRequestMessage, HttpStatusCode, JsonTypeInfo{ContractValidationProblemDto}, CancellationToken)"/> with a <see cref="HttpStatusCode.Created"/> success status, and for a repeated create also the location of the record.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="httpClient"/>, <paramref name="request"/> or <paramref name="validationProblemJson"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">Thrown when the request has no request URI, or its address has a query. The request is then not disposed.</exception>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="ct"/> is canceled while the request is in flight.</exception>
    public static async Task<HttpOutcome> Send(
        HttpClient httpClient,
        HttpRequestMessage request,
        Guid id,
        JsonTypeInfo<ContractValidationProblemDto> validationProblemJson,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(httpClient);
        ArgumentNullException.ThrowIfNull(request);
        var existing = Locate(request, id);
        var outcome = await HttpOutcomeMapper.Send(httpClient, request, HttpStatusCode.Created, validationProblemJson, ct).ConfigureAwait(false);

        return string.Equals(outcome.ProblemCode, ResultErrorCodes.AlreadyCreated, StringComparison.Ordinal)
            ? outcome with { Location = existing }
            : outcome;
    }

    private static Uri Locate(HttpRequestMessage request, Guid id)
    {
        var address = request.RequestUri?.OriginalString;
        if (string.IsNullOrEmpty(address) || address.Contains('?', StringComparison.Ordinal))
        {
            throw new ArgumentException("The create request needs an address without a query.", nameof(request));
        }

        return new Uri($"{address.TrimEnd('/')}/{id}", UriKind.RelativeOrAbsolute);
    }
}
