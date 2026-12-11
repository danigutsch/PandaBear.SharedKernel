namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>An HTTP handler that answers through a delegate and reports every disposal.</summary>
/// <param name="respond">Answers one request.</param>
/// <param name="disposed">Called each time the handler is disposed.</param>
internal sealed class CountingHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> respond, Action disposed) : HttpMessageHandler
{
    /// <inheritdoc />
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => await respond(request, cancellationToken).ConfigureAwait(false);

    /// <inheritdoc />
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            disposed();
        }

        base.Dispose(disposing);
    }
}
