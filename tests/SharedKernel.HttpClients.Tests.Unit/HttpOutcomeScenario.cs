using System.Net;

namespace SharedKernel.HttpClients.Tests.Unit;

/// <summary>
/// A client wired to a canned or failing handler, ready to send one request through <see cref="HttpOutcomeMapper" />.
/// It owns the handler and client lifetimes and never asserts.
/// </summary>
internal sealed class HttpOutcomeScenario : IDisposable
{
    private static readonly HttpOutcomeMapperTestsJsonContext Json = HttpOutcomeMapperTestsJsonContext.Default;

    private HttpOutcomeScenario(
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> respond,
        Uri? baseAddress,
        TimeSpan? timeout,
        long? maxResponseContentBufferSize)
    {
        Handler = new HttpOutcomeMapperTestHandler(respond);
        Client = new HttpClient(Handler, disposeHandler: false) { BaseAddress = baseAddress ?? Catalog };
        if (timeout is { } value)
        {
            Client.Timeout = value;
        }

        if (maxResponseContentBufferSize is { } limit)
        {
            Client.MaxResponseContentBufferSize = limit;
        }
    }

    /// <summary>Gets the catalog service address that clients use unless a scenario names another.</summary>
    public static Uri Catalog { get; } = new("https://catalog.example.test");

    /// <summary>Gets the admin service address.</summary>
    public static Uri Admin { get; } = new("https://admin.example.test");

    /// <summary>Gets the client that sends through the handler.</summary>
    public HttpClient Client { get; }

    /// <summary>Gets the handler that recorded the requests.</summary>
    public HttpOutcomeMapperTestHandler Handler { get; }

    /// <summary>Starts a scenario whose service answers every request with a fresh string body.</summary>
    /// <param name="statusCode">The response status code.</param>
    /// <param name="body">The response body text.</param>
    /// <param name="mediaType">The response media type.</param>
    /// <param name="baseAddress">The client base address, or <see langword="null" /> for the catalog.</param>
    /// <param name="timeout">The client timeout, or <see langword="null" /> for the default.</param>
    /// <param name="maxResponseContentBufferSize">The client response buffer limit, or <see langword="null" /> for the default.</param>
    /// <returns>The scenario.</returns>
    public static HttpOutcomeScenario Responding(
        HttpStatusCode statusCode,
        string body,
        string mediaType = "application/json",
        Uri? baseAddress = null,
        TimeSpan? timeout = null,
        long? maxResponseContentBufferSize = null)
    {
        return Responding(
            () => HttpOutcomeMapperTestResponses.Json(statusCode, body, mediaType),
            baseAddress,
            timeout,
            maxResponseContentBufferSize);
    }

    /// <summary>Starts a scenario whose service answers every request with a response created by <paramref name="response" />.</summary>
    /// <param name="response">Creates the response for one request.</param>
    /// <param name="baseAddress">The client base address, or <see langword="null" /> for the catalog.</param>
    /// <param name="timeout">The client timeout, or <see langword="null" /> for the default.</param>
    /// <param name="maxResponseContentBufferSize">The client response buffer limit, or <see langword="null" /> for the default.</param>
    /// <returns>The scenario.</returns>
    public static HttpOutcomeScenario Responding(
        Func<HttpResponseMessage> response,
        Uri? baseAddress = null,
        TimeSpan? timeout = null,
        long? maxResponseContentBufferSize = null)
    {
        return new HttpOutcomeScenario(
            (_, _) => Task.FromResult(response()),
            baseAddress,
            timeout,
            maxResponseContentBufferSize);
    }

    /// <summary>Starts a scenario whose service answers through <paramref name="send" />.</summary>
    /// <param name="send">Produces the response for each request.</param>
    /// <param name="baseAddress">The client base address, or <see langword="null" /> for the catalog.</param>
    /// <returns>The scenario.</returns>
    public static HttpOutcomeScenario Handling(
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send,
        Uri? baseAddress = null)
    {
        return new HttpOutcomeScenario(send, baseAddress, null, null);
    }

    /// <summary>Starts a scenario whose transport throws <paramref name="failure" /> for every request.</summary>
    /// <param name="failure">The exception to throw.</param>
    /// <returns>The scenario.</returns>
    public static HttpOutcomeScenario Failing(Exception failure)
    {
        return new HttpOutcomeScenario((_, _) => throw failure, null, null, null);
    }

    /// <summary>Sends a <c>GET</c> request and maps the response to an outcome that carries a payload.</summary>
    /// <param name="path">The request path.</param>
    /// <param name="success">The status code that counts as success.</param>
    /// <param name="cancellationToken">The caller token, or <see langword="null" /> for the test token.</param>
    /// <returns>The mapped outcome.</returns>
    public async Task<HttpOutcome<HttpOutcomeMapperTestPayload>> Get(
        string path = "/content",
        HttpStatusCode success = HttpStatusCode.OK,
        CancellationToken? cancellationToken = null)
    {
        return await Send(new HttpRequestMessage(HttpMethod.Get, path), success, cancellationToken);
    }

    /// <summary>Sends a <c>POST</c> request and maps the response to an outcome that carries a payload.</summary>
    /// <param name="path">The request path.</param>
    /// <param name="success">The status code that counts as success.</param>
    /// <param name="cancellationToken">The caller token, or <see langword="null" /> for the test token.</param>
    /// <returns>The mapped outcome.</returns>
    public async Task<HttpOutcome<HttpOutcomeMapperTestPayload>> Post(
        string path,
        HttpStatusCode success,
        CancellationToken? cancellationToken = null)
    {
        return await Send(new HttpRequestMessage(HttpMethod.Post, path), success, cancellationToken);
    }

    /// <summary>Sends a <c>POST</c> request and maps the response to an outcome without a payload.</summary>
    /// <param name="path">The request path.</param>
    /// <param name="success">The status code that counts as success.</param>
    /// <param name="cancellationToken">The caller token, or <see langword="null" /> for the test token.</param>
    /// <returns>The mapped outcome.</returns>
    public async Task<HttpOutcome> PostWithoutValue(
        string path,
        HttpStatusCode success,
        CancellationToken? cancellationToken = null)
    {
        return await SendWithoutValue(new HttpRequestMessage(HttpMethod.Post, path), success, cancellationToken);
    }

    /// <summary>Sends <paramref name="request" /> and maps the response to an outcome that carries a payload.</summary>
    /// <param name="request">The request, which the mapper takes ownership of.</param>
    /// <param name="success">The status code that counts as success.</param>
    /// <param name="cancellationToken">The caller token, or <see langword="null" /> for the test token.</param>
    /// <param name="validateValue">The value predicate, or <see langword="null" /> to send without one.</param>
    /// <returns>The mapped outcome.</returns>
    public async Task<HttpOutcome<HttpOutcomeMapperTestPayload>> Send(
        HttpRequestMessage request,
        HttpStatusCode success,
        CancellationToken? cancellationToken = null,
        Func<HttpOutcomeMapperTestPayload, bool>? validateValue = null)
    {
        var token = cancellationToken ?? TestContext.Current.CancellationToken;
        return validateValue is null
            ? await HttpOutcomeMapper.Send(Client, request, success, Json.HttpOutcomeMapperTestPayload, Json.ContractValidationProblemDto, token)
            : await HttpOutcomeMapper.Send(Client, request, success, Json.HttpOutcomeMapperTestPayload, Json.ContractValidationProblemDto, validateValue, token);
    }

    /// <summary>Sends <paramref name="request" /> and maps the response to an outcome without a payload.</summary>
    /// <param name="request">The request, which the mapper takes ownership of.</param>
    /// <param name="success">The status code that counts as success.</param>
    /// <param name="cancellationToken">The caller token, or <see langword="null" /> for the test token.</param>
    /// <returns>The mapped outcome.</returns>
    public async Task<HttpOutcome> SendWithoutValue(
        HttpRequestMessage request,
        HttpStatusCode success,
        CancellationToken? cancellationToken = null)
    {
        return await HttpOutcomeMapper.Send(
            Client,
            request,
            success,
            Json.ContractValidationProblemDto,
            cancellationToken ?? TestContext.Current.CancellationToken);
    }

    /// <summary>Sends a request to <c>/export</c> and hands the successful response and its stream to a <see cref="StreamDownload" />.</summary>
    /// <param name="method">The request method.</param>
    /// <param name="requiredMediaType">The media type a success must have, or <see langword="null" /> for any.</param>
    /// <param name="cancellationToken">The caller token, or <see langword="null" /> for the test token.</param>
    /// <returns>The mapped outcome.</returns>
    public async Task<HttpOutcome<StreamDownload>> Download(
        HttpMethod method,
        string? requiredMediaType,
        CancellationToken? cancellationToken = null)
    {
        return await HttpOutcomeMapper.SendStream(
            Client,
            new HttpRequestMessage(method, "/export"),
            HttpStatusCode.OK,
            requiredMediaType,
            Json.ContractValidationProblemDto,
            static (message, stream) => new StreamDownload(message, stream),
            cancellationToken ?? TestContext.Current.CancellationToken);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        Client.Dispose();
        Handler.Dispose();
    }
}
