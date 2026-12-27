using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using SharedKernel.IO;

namespace SharedKernel.Android;

/// <summary>Reads public release metadata.</summary>
internal static class ReleaseMetadata
{
    private const int MaxBytes = 32 * 1024 * 1024;
    private const string UserAgent = "sharedkernel-android/1.0 (+https://github.com/danigutsch/PandaBear.SharedKernel)";
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(20);

    /// <summary>Requests one document.</summary>
    /// <returns>The JSON when the answer is OK, comes from the same address and can be read, and the status, or <see langword="null"/> when no answer arrived.</returns>
    public static async Task<(JsonNode? Body, int? Status)> Read(HttpClient client, Uri address, TimeProvider time, CancellationToken cancellationToken)
    {
        using CancellationTokenSource timeout = new(Timeout, time);
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token);
        using HttpRequestMessage request = new(HttpMethod.Get, address);
        request.Headers.UserAgent.ParseAdd(UserAgent);
        request.Headers.Accept.ParseAdd(address.IdnHost == "api.github.com" ? "application/vnd.github+json" : "application/json");
        try
        {
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, limit.Token).ConfigureAwait(false);

            // WHY: A handler that follows redirects changes the address of the request.
            if (response.StatusCode != HttpStatusCode.OK || response.RequestMessage?.RequestUri is { } answered && answered != address)
            {
                return (null, (int)response.StatusCode);
            }

            var content = await BoundedReader.ReadContent(response.Content, MaxBytes, limit.Token).ConfigureAwait(false);
            return (content is null ? null : JsonNode.Parse(content, documentOptions: new JsonDocumentOptions { AllowDuplicateProperties = false }), (int)HttpStatusCode.OK);
        }
        catch (JsonException)
        {
            return (null, (int)HttpStatusCode.OK);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return (null, null);
        }
        catch (Exception exception) when (exception is HttpRequestException or IOException)
        {
            return (null, null);
        }
    }
}
