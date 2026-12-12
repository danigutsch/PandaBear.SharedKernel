using System.Net;

namespace SharedKernel.IO.Tests.Unit;

/// <summary>Answers each request with the next scripted response and counts the requests it received.</summary>
internal sealed class ScriptedDownloads : HttpMessageHandler
{
    private readonly Queue<HttpResponseMessage> _responses = new();

    /// <summary>The number of requests sent so far.</summary>
    public int Requests { get; private set; }

    /// <summary>Scripts a successful response with the given body.</summary>
    public ScriptedDownloads Serve(byte[] body)
    {
        _responses.Enqueue(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(body) });
        return this;
    }

    /// <summary>Scripts a response without a body.</summary>
    public ScriptedDownloads Fail(HttpStatusCode status)
    {
        _responses.Enqueue(new HttpResponseMessage(status));
        return this;
    }

    /// <inheritdoc />
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Requests++;
        return Task.FromResult(_responses.Dequeue());
    }

    /// <summary>Downloads through this handler with a client that lives only for the call.</summary>
    public async Task<byte[]> Read(Uri uri, System.Security.Cryptography.HashAlgorithmName algorithm, ReadOnlyMemory<byte> digest, int maxBytes, CancellationToken ct)
    {
        using var client = new HttpClient(this, disposeHandler: false);
        return await PinnedDownload.Read(client, uri, algorithm, digest, maxBytes, ct);
    }
}
