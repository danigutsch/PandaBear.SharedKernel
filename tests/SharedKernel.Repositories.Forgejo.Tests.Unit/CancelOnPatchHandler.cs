namespace SharedKernel.Repositories.Forgejo.Tests.Unit;

/// <summary>Cancels the caller when the request that closes a pull request arrives, as a service that stops at that moment does.</summary>
internal sealed class CancelOnPatchHandler(HttpMessageHandler inner, CancellationTokenSource caller) : DelegatingHandler(inner)
{
    /// <inheritdoc />
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        if (request.Method == HttpMethod.Patch)
        {
            await caller.CancelAsync();
            cancellationToken.ThrowIfCancellationRequested();
        }

        return await base.SendAsync(request, cancellationToken);
    }
}
