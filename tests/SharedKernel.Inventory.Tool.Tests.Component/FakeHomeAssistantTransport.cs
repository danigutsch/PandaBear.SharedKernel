namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>The network in front of the in-memory appliance: while its process is restarting, probes of the root and of the published path find nothing listening.</summary>
internal sealed class FakeHomeAssistantTransport(FakeHomeAssistantCore core) : DelegatingHandler(DnsRecordOperator.Transport())
{
    /// <inheritdoc />
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        if (core.Drop(request.RequestUri!.AbsolutePath))
        {
            throw new HttpRequestException("Connection refused.");
        }

        if (core.UploadLost && request.RequestUri.AbsolutePath.EndsWith("/upload", StringComparison.Ordinal))
        {
            throw new HttpRequestException("The connection was closed.");
        }

        var response = await base.SendAsync(request, cancellationToken).ConfigureAwait(false);
        // The process closes the connection on its way down, so the answer to the restart call may never arrive.
        return core.ReplyLost && request.RequestUri.AbsolutePath.EndsWith("/restart", StringComparison.Ordinal) ? throw new HttpRequestException("The connection was closed.") : response;
    }
}
