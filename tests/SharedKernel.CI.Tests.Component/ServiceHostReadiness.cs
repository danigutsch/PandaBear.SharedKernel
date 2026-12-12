namespace SharedKernel.CI.Tests.Component;

/// <summary>
/// Waits until a service host is ready and then stops it whatever the wait did, keeping a failed stop for the test to assert on.
/// </summary>
internal static class ServiceHostReadiness
{
    /// <summary>
    /// Returns the values that <paramref name="host"/> handed over once it was ready, and the failure of its stop, if any. A failed
    /// wait still stops the host and then rethrows.
    /// </summary>
    public static async Task<(IReadOnlyList<(string Variable, string Value)> Values, InvalidOperationException? StopFailure)> WaitThenStop(
        ServiceHost host,
        CancellationToken cancellationToken)
    {
        IReadOnlyList<(string Variable, string Value)> values;
        InvalidOperationException? stopFailure = null;
        try
        {
            values = await host.WaitUntilReady(TimeProvider.System, cancellationToken);
        }
        finally
        {
            try
            {
                await host.Stop(TimeProvider.System);
            }
            catch (InvalidOperationException exception)
            {
                stopFailure = exception;
            }
        }

        return (values, stopFailure);
    }
}
