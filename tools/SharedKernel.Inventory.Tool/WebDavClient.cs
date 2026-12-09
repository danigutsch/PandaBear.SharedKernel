using System.Net;
using System.Net.Http.Headers;
using System.Text;
using SharedKernel.IO;

namespace SharedKernel.Inventory.Tool;

/// <summary>Exchanges collection and resource requests with one WebDAV origin using bounded response reads.</summary>
internal sealed class WebDavClient(HttpClient client, TimeSpan timeout, AuthenticationHeaderValue? authorization = null)
{
    private static readonly HttpMethod PropFind = new("PROPFIND");
    private static readonly HttpMethod MoveMethod = new("MOVE");

    /// <summary>Checks the status of an authenticated or anonymous depth-zero collection request.</summary>
    internal async Task<bool> Probe(Uri collection, HttpStatusCode expected, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(PropFind, collection);
        request.Headers.Add("Depth", "0");
        request.Content = new StringContent("""<propfind xmlns="DAV:"><prop/></propfind>""", Encoding.UTF8, "application/xml");
        return (await Send(request, null, ct).ConfigureAwait(false)).Status == expected;
    }

    /// <summary>Creates a new resource without replacing an existing object.</summary>
    internal async Task<HttpStatusCode> Create(Uri resource, byte[] bytes, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Put, resource);
        request.Headers.IfNoneMatch.Add(EntityTagHeaderValue.Any);
        request.Content = new ByteArrayContent(bytes);
        request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/xml");
        return (await Send(request, null, ct).ConfigureAwait(false)).Status;
    }

    /// <summary>Moves the staged resource over the independently reserved destination.</summary>
    internal async Task<bool> Move(Uri staged, Uri target, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(MoveMethod, staged);
        request.Headers.Add("Destination", target.AbsoluteUri);
        request.Headers.Add("Overwrite", "T");
        return Written((await Send(request, null, ct).ConfigureAwait(false)).Status);
    }

    /// <summary>Checks that a named resource is absent after cleanup.</summary>
    internal async Task<bool> Delete(Uri resource, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Delete, resource);
        var (status, _) = await Send(request, null, ct).ConfigureAwait(false);
        if (status is not (HttpStatusCode.OK or HttpStatusCode.NoContent or HttpStatusCode.NotFound))
        {
            return false;
        }

        using var verify = new HttpRequestMessage(HttpMethod.Get, resource);
        return (await Send(verify, null, ct).ConfigureAwait(false)).Status == HttpStatusCode.NotFound;
    }

    /// <summary>Reads the resource up to the exact expected length, including after an ambiguous write.</summary>
    internal async Task<(HttpStatusCode Status, bool Matches)> Read(Uri resource, byte[] expected, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, resource);
        return await Send(request, expected, ct).ConfigureAwait(false);
    }

    /// <summary>Recognizes native success responses to DAV writes.</summary>
    internal static bool Written(HttpStatusCode status) => status is HttpStatusCode.OK or HttpStatusCode.Created or HttpStatusCode.NoContent;

    /// <summary>Recognizes a transport failure or request deadline while preserving caller cancellation.</summary>
    internal static bool Failed(Exception error, CancellationToken ct)
        => error is HttpRequestException or IOException || (error is OperationCanceledException && !ct.IsCancellationRequested);

    private async Task<(HttpStatusCode Status, bool Matches)> Send(HttpRequestMessage request, byte[]? expected, CancellationToken ct)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(timeout);
        request.Headers.Authorization = authorization;
        using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, deadline.Token).ConfigureAwait(false);
        var bytes = response.StatusCode == HttpStatusCode.OK && expected is not null
            ? await BoundedReader.ReadContent(response.Content, expected.Length, deadline.Token).ConfigureAwait(false) : null;
        return (response.StatusCode, bytes is not null && bytes.AsSpan().SequenceEqual(expected));
    }
}
