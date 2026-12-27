namespace SharedKernel.Workstation.Tool.Tests.Component;

/// <summary>Fails a test that sends a request without an answer of its own.</summary>
internal sealed class RefusingHttpMessageHandler : HttpMessageHandler
{
    /// <inheritdoc />
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
        throw new InvalidOperationException("The host has no GitHub.");
}
