namespace SharedKernel.GitHubApp.Tests.Unit;

/// <summary>Refuses a request that arrives with a canceled token before the fake records it, as a real transport does.</summary>
internal sealed class CanceledRequestGuard(HttpMessageHandler inner) : DelegatingHandler(inner)
{
    /// <inheritdoc />
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return await base.SendAsync(request, cancellationToken).ConfigureAwait(false);
    }
}
