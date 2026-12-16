namespace SharedKernel.HttpClients.Tests.Unit;

/// <summary>A download that owns its response, as a caller of a streamed send does.</summary>
/// <param name="response">The response to dispose with the download.</param>
/// <param name="body">The response body.</param>
internal sealed class StreamDownload(HttpResponseMessage response, Stream body) : IDisposable
{
    /// <summary>The response that this download owns.</summary>
    public HttpResponseMessage Response { get; } = response;

    /// <summary>The response body.</summary>
    public Stream Body { get; } = body;

    /// <inheritdoc />
    public void Dispose() => Response.Dispose();
}
