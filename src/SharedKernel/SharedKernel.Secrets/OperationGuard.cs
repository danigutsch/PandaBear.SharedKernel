using SharedKernel.Processes;

namespace SharedKernel.Secrets;

/// <summary>Reports the failures of an operation as one line and an exit code.</summary>
internal static class OperationGuard
{
    /// <summary>Runs an operation and turns a refusal or an input or output failure into one escaped line and the exit code <paramref name="refused"/>.</summary>
    /// <exception cref="ArgumentNullException"><paramref name="error"/> is <see langword="null"/>.</exception>
    public static async Task<int> Run(TextWriter error, Func<Task<int>> operation, CancellationToken cancellationToken, int refused = ToolExitCodes.NoResult)
    {
        ArgumentNullException.ThrowIfNull(error);
        try
        {
            return await operation().ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is InvalidOperationException or IOException or UnauthorizedAccessException or PlatformNotSupportedException)
        {
            _ = await EscapedOutput.Failure(error, exception.Message, cancellationToken).ConfigureAwait(false);
            return refused;
        }
    }
}
