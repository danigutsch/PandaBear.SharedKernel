namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>An HTTP handler that never answers and ends only when the request is cancelled.</summary>
internal sealed class HangingHandler : HttpMessageHandler
{
    /// <inheritdoc />
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        await Task.Delay(Timeout.Infinite, cancellationToken);
        throw new InvalidOperationException("The wait cannot end without a cancellation.");
    }
}
