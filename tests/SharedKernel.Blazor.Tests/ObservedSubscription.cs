namespace SharedKernel.Blazor.Tests;

/// <summary>A subscription of <see cref="ObservedChangeSignals"/> that reports when it is ended.</summary>
/// <param name="inner">The subscription that does the work.</param>
/// <param name="ended">Called when the subscription is ended.</param>
internal sealed class ObservedSubscription(IDisposable inner, Action ended) : IDisposable
{
    /// <inheritdoc />
    public void Dispose()
    {
        inner.Dispose();
        ended();
    }
}
