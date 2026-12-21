namespace SharedKernel.Messaging.IntegrationEvents.Tests.Component;

/// <summary>
/// Assertions on what a <see cref="CapturingIntegrationEventHandler"/> recorded.
/// </summary>
internal static class CapturingIntegrationEventHandlerShouldExtensions
{
    /// <summary>
    /// Asserts that the handler was disposed asynchronously exactly once.
    /// </summary>
    public static void ShouldHaveBeenDisposedAsynchronouslyOnce(this CapturingIntegrationEventHandler handler)
    {
        handler.IsDisposedAsynchronously.ShouldBeTrue();
        handler.DisposeAsyncCount.ShouldBe(1);
    }
}
