using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using SharedKernel.Forgejo;

namespace SharedKernel.CI.Forgejo;

/// <summary>Sends the upload of one file to the generic package registry and turns its answer into the failure it means.</summary>
internal static class ForgejoPackageUpload
{
    private const int BufferSize = 81_920;

    /// <summary>Puts <paramref name="content"/> at <paramref name="address"/> with <paramref name="client"/>, which carries the token.</summary>
    /// <exception cref="InvalidOperationException">The version already holds a file of that name.</exception>
    /// <exception cref="HttpRequestException">The instance answered with another status than 201 Created.</exception>
    /// <exception cref="TimeoutException">The upload took longer than the timeout.</exception>
    public static async Task Put(HttpClient client, Uri address, Stream content, string owner, (TimeSpan Timeout, TimeProvider Clock) limit, CancellationToken ct)
    {
        client.Timeout = Timeout.InfiniteTimeSpan;
        using var timeout = new CancellationTokenSource(limit.Timeout, limit.Clock);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct, timeout.Token);
        using var request = new HttpRequestMessage(HttpMethod.Put, address) { Content = new StreamContent(content, BufferSize) };
        request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        HttpStatusCode status;
        try
        {
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, linked.Token).ConfigureAwait(false);
            status = response.StatusCode;
        }
        catch (OperationCanceledException exception) when (timeout.IsCancellationRequested && !ct.IsCancellationRequested)
        {
            throw new TimeoutException(
                string.Create(CultureInfo.InvariantCulture, $"PUT {address} did not finish within {limit.Timeout.TotalMinutes} minutes."), exception);
        }

        var refused = ForgejoResponses.Refused("PUT", address, status);
        switch (status)
        {
            case HttpStatusCode.Created:
                return;
            case HttpStatusCode.Conflict:
                throw new InvalidOperationException($"{address} already exists, and a file of a package version is never replaced. Upload the file as another version.");
            case HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden:
                throw new HttpRequestException($"{refused} {ForgejoToken.VariableNames[0]} must hold a token that may write the packages of {owner}.", null, status);
            default:
                throw new HttpRequestException(refused, null, status);
        }
    }
}
