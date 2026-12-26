using SharedKernel.InputNormalization;
using SharedKernel.Processes;

namespace SharedKernel.Repositories;

/// <summary>Turns a refused signing run into a message and an exit code.</summary>
internal static class SigningRefusal
{
    /// <summary>
    /// Returns the exit code of <paramref name="run"/>, or <see cref="ToolExitCodes.NoResult"/> after it wrote why the run
    /// was refused, with backslashes and control characters escaped.
    /// </summary>
    public static async Task<int> Report(TextWriter error, Func<Task<int>> run, CancellationToken cancellationToken)
    {
        try
        {
            return await run().ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException
            or InvalidDataException or ArgumentException or TimeoutException or PlatformNotSupportedException or EntryPointNotFoundException)
        {
            foreach (var line in EscapeLines(exception.Message))
            {
                await error.WriteLineAsync(line.AsMemory(), cancellationToken).ConfigureAwait(false);
            }

            return ToolExitCodes.NoResult;
        }
    }

    /// <summary>
    /// Escapes text that others can choose. A backslash is doubled, so that a typed <c>\u202E</c> does not look like the
    /// escape of the character.
    /// </summary>
    public static string Escape(string text) => ControlCharacters.Escape(DoubleBackslashes(text));

    /// <summary>Escapes each line of a text like <see cref="Escape"/>.</summary>
    public static string[] EscapeLines(string text) => ControlCharacters.EscapeLines(DoubleBackslashes(text));

    private static string DoubleBackslashes(string text) => text.Replace("\\", "\\\\", StringComparison.Ordinal);
}
