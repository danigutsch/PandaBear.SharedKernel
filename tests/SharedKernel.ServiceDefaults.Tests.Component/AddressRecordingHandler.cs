using System.Net;

namespace SharedKernel.ServiceDefaults.Tests.Component;

/// <summary>A server that answers 200 and remembers the address of the last request.</summary>
internal sealed class AddressRecordingHandler : HttpMessageHandler
{
    /// <summary>Gets the address of the last request, or <see langword="null"/> when none arrived.</summary>
    internal Uri? SentTo { get; private set; }

    /// <inheritdoc />
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        SentTo = request.RequestUri;
        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
    }
}
