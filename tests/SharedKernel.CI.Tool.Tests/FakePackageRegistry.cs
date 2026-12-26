using System.Net;

namespace SharedKernel.CI.Tool.Tests;

/// <summary>
/// Answers like the generic package registry of a Forgejo instance, without a network: a <c>PUT</c> with the token of the
/// owner stores a file once, a second one for the same address conflicts, and a <c>GET</c> serves the stored file to
/// anyone while the owner is public.
/// </summary>
/// <param name="token">The only token that may write.</param>
internal sealed class FakePackageRegistry(string token) : HttpMessageHandler
{
    /// <summary>Gets the stored files by address.</summary>
    public Dictionary<string, byte[]> Files { get; } = new(StringComparer.Ordinal);

    /// <summary>Gets every request, in arrival order.</summary>
    public List<FakePackageRequest> Requests { get; } = [];

    /// <summary>Gets or sets whether the owner is public, so that its packages are served without credentials.</summary>
    public bool OwnerIsPublic { get; set; } = true;

    /// <summary>Gets or sets what a download serves for the stored bytes, such as what a broken cache in front of the instance makes of them.</summary>
    public Func<byte[], byte[]> Serve { get; set; } = static stored => stored;

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var address = request.RequestUri!.AbsoluteUri;
        var authorization = request.Headers.Authorization?.ToString();
        Requests.Add(new FakePackageRequest(request.Method.Method, address, authorization));
        if (request.Method == HttpMethod.Put)
        {
            if (authorization != "token " + token)
            {
                return new HttpResponseMessage(HttpStatusCode.Unauthorized);
            }

            if (Files.ContainsKey(address))
            {
                return new HttpResponseMessage(HttpStatusCode.Conflict);
            }

            Files[address] = await request.Content!.ReadAsByteArrayAsync(cancellationToken);
            return new HttpResponseMessage(HttpStatusCode.Created);
        }

        return OwnerIsPublic && Files.TryGetValue(address, out var stored)
            ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(Serve(stored)) }
            : new HttpResponseMessage(HttpStatusCode.NotFound);
    }
}
