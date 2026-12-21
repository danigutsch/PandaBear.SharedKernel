using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using SharedKernel.IO;

namespace SharedKernel.AI.Models;

/// <summary>Sends requests to a provider with a time limit and a size limit.</summary>
/// <param name="settings">How to reach the provider.</param>
/// <param name="client">Sends the requests.</param>
/// <param name="clock">Measures the time limit.</param>
internal sealed class ModelHttp(ModelProviderSettings settings, HttpClient client, TimeProvider clock)
{
    private const int MaxAnswerBytes = 32 * 1024 * 1024;

    /// <summary>Creates the handler of <see cref="ModelProvider.CreateHttpClient"/>.</summary>
    public static SocketsHttpHandler CreateHandler() => new()
    {
        AllowAutoRedirect = false,
        PooledConnectionLifetime = TimeSpan.FromMinutes(5),
        Proxy = new LocalFirstProxy(HttpClient.DefaultProxy),
    };

    /// <summary>Sends a request.</summary>
    /// <param name="address">Where it goes.</param>
    /// <param name="body">What it says, or <see langword="null"/> to read something.</param>
    /// <param name="ct">Cancels the request.</param>
    /// <exception cref="ModelRequestException">The request failed.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="ct"/> was canceled.</exception>
    public async Task<ModelAnswer> Send(Uri address, JsonObject? body, CancellationToken ct)
    {
        using var message = Message(address, body);
        using var timeout = new CancellationTokenSource(settings.Timeout, clock);
        using var either = CancellationTokenSource.CreateLinkedTokenSource(ct, timeout.Token);
        try
        {
            using var response = await client.SendAsync(message, HttpCompletionOption.ResponseHeadersRead, either.Token).ConfigureAwait(false);
            var content = await BoundedReader.ReadContent(response.Content, MaxAnswerBytes, either.Token).ConfigureAwait(false) ?? throw JsonReading.Invalid();
            if (response.StatusCode is HttpStatusCode.OK)
            {
                return new ModelAnswer(Parse(content) ?? throw JsonReading.Invalid(), response.Headers);
            }

            throw Failure(response, Parse(content) ?? default);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            // WHY: The client can have a time limit of its own.
            throw new ModelRequestException("The model did not answer in time.");
        }
        catch (Exception exception) when (exception is HttpRequestException or IOException)
        {
            // WHY: The message of the transport can hold details of the request.
            throw new ModelRequestException("The provider could not be reached.");
        }
    }

    private static JsonElement? Parse(byte[] content)
    {
        try
        {
            return JsonElement.Parse(content);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private ModelRequestException Failure(HttpResponseMessage response, JsonElement body)
    {
        try
        {
            return ModelFailure.FromStatus(settings.Kind, response.StatusCode, response.Headers, body, clock.GetUtcNow());
        }
        catch (InvalidOperationException)
        {
            // WHY: The body has text that cannot be read, so only the status counts.
            return ModelFailure.FromStatus(settings.Kind, response.StatusCode, response.Headers, default, clock.GetUtcNow());
        }
    }

    private HttpRequestMessage Message(Uri address, JsonObject? body)
    {
        var message = new HttpRequestMessage(body is null ? HttpMethod.Get : HttpMethod.Post, address);
        if (!string.IsNullOrEmpty(settings.Key))
        {
            message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", settings.Key);
        }

        if (body is not null)
        {
            message.Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json");
        }

        return message;
    }
}
