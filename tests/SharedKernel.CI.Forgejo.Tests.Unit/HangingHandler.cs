namespace SharedKernel.CI.Forgejo.Tests.Unit;

/// <summary>Never answers: every request waits until it is cancelled.</summary>
internal sealed class HangingHandler : HttpMessageHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
        throw new InvalidOperationException("The delay ends only by cancellation.");
    }
}
