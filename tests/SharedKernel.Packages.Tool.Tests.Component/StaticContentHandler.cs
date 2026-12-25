using System.Net;

namespace SharedKernel.Packages.Tool.Tests.Component;

/// <summary>Answers every request with the same content.</summary>
internal sealed class StaticContentHandler(byte[] content) : HttpMessageHandler
{
    /// <inheritdoc />
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
        Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(content) });
}
