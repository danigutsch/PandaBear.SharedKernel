using SharedKernel.InputNormalization;
using SharedKernel.Processes;

namespace SharedKernel.Repositories;

/// <summary>Turns a refused signing run into a message and an exit code.</summary>
internal static class SigningRefusal
{
    /// <summary>
    /// Returns the exit code of <paramref name="run"/>, or <see cref="ToolExitCodes.NoResult"/> after it wrote why the run
    /// was refused, with control characters escaped.
    /// </summary>
    public static async Task<int> Report(TextWriter error, Func<Task<int>> run, CancellationToken cancellationToken)
    {
        try
        {
            return await run().ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException
            or InvalidDataException or ArgumentException or TimeoutException)
        {
            foreach (var line in ControlCharacters.EscapeLines(exception.Message))
            {
                await error.WriteLineAsync(line.AsMemory(), cancellationToken).ConfigureAwait(false);
            }

            return ToolExitCodes.NoResult;
        }
    }
}
