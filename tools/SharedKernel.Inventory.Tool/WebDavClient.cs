using System.Net;
using System.Net.Http.Headers;
using System.Text;

namespace SharedKernel.Inventory.Tool;

/// <summary>Exchanges collection and resource requests with one WebDAV origin using bounded response reads.</summary>
internal sealed class WebDavClient(HttpClient client, TimeSpan timeout, AuthenticationHeaderValue? authorization = null)
{
    private static readonly HttpMethod PropFind = new("PROPFIND");
    private static readonly HttpMethod MoveMethod = new("MOVE");

    /// <summary>Checks the status of an authenticated or anonymous depth-zero collection request.</summary>
    public async Task<bool> Probe(Uri collection, HttpStatusCode expected, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(PropFind, collection);
        request.Headers.Add("Depth", "0");
        request.Content = new StringContent("""<propfind xmlns="DAV:"><prop/></propfind>""", Encoding.UTF8, "application/xml");
        var response = await Send(request, null, ct).ConfigureAwait(false);
        return response.Status == expected;
    }

    /// <summary>Creates a new resource without replacing an existing object.</summary>
    public async Task<HttpStatusCode> Create(Uri resource, byte[] bytes, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Put, resource);
        request.Headers.IfNoneMatch.Add(EntityTagHeaderValue.Any);
        request.Content = new ByteArrayContent(bytes);
        request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/xml");
        var response = await Send(request, null, ct).ConfigureAwait(false);
        return response.Status;
    }

    /// <summary>Moves the staged resource over the independently reserved destination.</summary>
    public async Task<bool> Move(Uri staged, Uri target, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(MoveMethod, staged);
        request.Headers.Add("Destination", target.AbsoluteUri);
        request.Headers.Add("Overwrite", "T");
        var response = await Send(request, null, ct).ConfigureAwait(false);
        return Written(response.Status);
    }

    /// <summary>Checks that a named resource is absent after cleanup.</summary>
    public async Task<bool> Delete(Uri resource, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Delete, resource);
        var (status, _) = await Send(request, null, ct).ConfigureAwait(false);
        if (status is not (HttpStatusCode.OK or HttpStatusCode.NoContent or HttpStatusCode.NotFound))
        {
            return false;
        }

        using var verify = new HttpRequestMessage(HttpMethod.Get, resource);
        var response = await Send(verify, null, ct).ConfigureAwait(false);
        return response.Status == HttpStatusCode.NotFound;
    }

    /// <summary>Reads the resource up to the exact expected length, including after an ambiguous write.</summary>
    public async Task<(HttpStatusCode Status, bool Matches)> Read(Uri resource, byte[] expected, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, resource);
        return await Send(request, expected, ct).ConfigureAwait(false);
    }

    /// <summary>Recognizes native success responses to DAV writes.</summary>
    public static bool Written(HttpStatusCode status) => status is HttpStatusCode.OK or HttpStatusCode.Created or HttpStatusCode.NoContent;

    private async Task<(HttpStatusCode Status, bool Matches)> Send(HttpRequestMessage request, byte[]? expected, CancellationToken ct)
    {
        request.Headers.Authorization = authorization;
        return await OperatorHttp.Send(client, request, timeout, response => response.StatusCode == HttpStatusCode.OK && expected is not null ? expected.Length : null,
            (response, bytes) => (response.StatusCode, bytes is not null && bytes.AsSpan().SequenceEqual(expected)), ct).ConfigureAwait(false);
    }
}
