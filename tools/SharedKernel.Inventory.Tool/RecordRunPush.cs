using System.Globalization;
using System.Net.Http.Headers;
using System.Text;

namespace SharedKernel.Inventory.Tool;

/// <summary>Pushes rendered series to the metrics store's import URL and describes a failure without naming the URL.</summary>
internal static class RecordRunPush
{
    /// <summary>Sends the body once.</summary>
    /// <param name="transport">Creates the HTTP transport.</param>
    /// <param name="url">The import URL.</param>
    /// <param name="body">The series in the text exposition format.</param>
    /// <param name="deadline">How long the store has to answer.</param>
    /// <param name="ct">Cancels the request.</param>
    /// <returns><see langword="null"/> when the store accepted the body, otherwise a short reason that holds neither the URL nor anything the store said.</returns>
    internal static async Task<string?> Send(Func<HttpMessageHandler> transport, Uri url, string body, TimeSpan deadline, CancellationToken ct)
    {
        try
        {
            using var handler = transport();
            using var http = new HttpClient(handler, disposeHandler: false) { Timeout = Timeout.InfiniteTimeSpan };
            using var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = new StringContent(body, new UTF8Encoding(false), new MediaTypeHeaderValue("text/plain")) };
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
            limit.CancelAfter(deadline);
            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, limit.Token).ConfigureAwait(false);
            return response.IsSuccessStatusCode ? null : string.Create(CultureInfo.InvariantCulture, $"the store answered HTTP {(int)response.StatusCode}");
        }
        catch (Exception ex) when (DnsRecordOperator.IsOperationFailure(ex, ct))
        {
            return ex is OperationCanceledException ? "the store did not answer in time" : "the store could not be reached";
        }
    }
}
