using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using SharedKernel.IO;

namespace SharedKernel.Repositories;

/// <summary>Sends requests to a forge with a time limit and a size limit, and reports failures without repeating what the forge answered.</summary>
/// <param name="operation">What the requests are for, such as <c>GitHub label sync</c>; it starts every message.</param>
/// <param name="maxResponseBytes">The largest answer that is read.</param>
/// <param name="timeProvider">Measures the time limit.</param>
/// <param name="addHeaders">Adds the headers that every request needs, or <see langword="null"/>.</param>
/// <param name="refused">
/// Creates the exception for a refused request from its message and the status of the answer, for a caller that reports
/// the status, or <see langword="null"/> for an <see cref="InvalidOperationException"/> with that message.
/// </param>
internal sealed class ForgeHttp(string operation, int maxResponseBytes, TimeProvider timeProvider, Action<HttpRequestHeaders>? addHeaders = null, Func<string, HttpStatusCode, Exception>? refused = null)
{
    private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(30);

    /// <summary>Sends a request.</summary>
    /// <exception cref="InvalidOperationException">
    /// The forge refuses the request, its answer is too large, or the transport fails. A refusal is the exception of
    /// <c>refused</c> when the caller gave one.
    /// </exception>
    /// <exception cref="OperationCanceledException">The caller cancelled.</exception>
    /// <exception cref="TimeoutException">The forge does not answer within 30 seconds.</exception>
    public async Task<ForgeAnswer> Send(HttpClient client, ForgeRequest request, CancellationToken cancellationToken)
    {
        using var message = Message(request);
        using var timeout = new CancellationTokenSource(RequestTimeout, timeProvider);
        using var requestCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token);
        try
        {
            using var response = await client.SendAsync(message, HttpCompletionOption.ResponseHeadersRead, requestCancellation.Token).ConfigureAwait(false);
            if (response.StatusCode != request.Expected && response.StatusCode != request.Handled && !request.Hidden.Contains(response.StatusCode))
            {
                // WHY: Only the status code is reported; the response can echo request details.
                var refusal = string.Create(CultureInfo.InvariantCulture, $"{operation} failed with HTTP {(int)response.StatusCode}{request.FailureDetail}");
                throw refused?.Invoke(refusal, response.StatusCode) ?? new InvalidOperationException(refusal);
            }

            var content = await BoundedReader.ReadContent(response.Content, maxResponseBytes, requestCancellation.Token).ConfigureAwait(false)
                ?? throw new InvalidOperationException($"{operation} response exceeded the allowed size.");
            return new ForgeAnswer(response.StatusCode, content, response.Headers);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw new OperationCanceledException(cancellationToken);
        }
        catch (OperationCanceledException) when (timeout.IsCancellationRequested)
        {
            throw new TimeoutException(string.Create(CultureInfo.InvariantCulture, $"{operation} timed out after {RequestTimeout.TotalSeconds} seconds."));
        }
        catch (Exception exception) when (exception is HttpRequestException or IOException)
        {
            // WHY: The transport message can carry request details, so it is never echoed.
            throw new InvalidOperationException($"{operation} request failed.");
        }
    }

    private HttpRequestMessage Message(ForgeRequest request)
    {
        var message = new HttpRequestMessage(request.Method, request.Address);
        addHeaders?.Invoke(message.Headers);
        if (request.EntityTag is not null)
        {
            message.Headers.TryAddWithoutValidation("If-None-Match", request.EntityTag);
        }

        if (request.Body is not null)
        {
            message.Content = new ByteArrayContent(request.Body);
            message.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json") { CharSet = Encoding.UTF8.WebName };
        }

        return message;
    }
}
