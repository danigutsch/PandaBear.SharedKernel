using System.CommandLine;
using SharedKernel.Processes;

namespace SharedKernel.Custody;

/// <summary>
/// The one way to recognize and report an input, such as a site declaration, that cannot be read or trusted: the
/// diagnostic names what is wrong with it, never a path or a value.
/// </summary>
public static class InputFailure
{
    /// <summary>
    /// Returns whether the exception is one that reading or reading back an input can raise: an I/O or access failure, a
    /// malformed value, an invalid path or text (including invalid UTF-8) or an unsupported path.
    /// </summary>
    public static bool Handles(Exception exception)
        => exception is IOException or UnauthorizedAccessException or FormatException or ArgumentException or NotSupportedException;

    /// <summary>
    /// Returns <c>Invalid {what}: {reason}</c> for a malformed input, whose message the reader wrote, and
    /// <c>Invalid {what}.</c> for any other failure, whose message may name a path.
    /// </summary>
    /// <param name="what">What was being read, as <c>Forgejo site declaration</c>.</param>
    /// <param name="exception">The failure.</param>
    public static string Message(string what, Exception exception)
        => exception is FormatException ? $"Invalid {what}: {exception.Message}" : $"Invalid {what}.";

    /// <summary>Writes the diagnostic and returns <see cref="ToolExitCodes.NoResult"/>.</summary>
    /// <param name="io">The streams of the invocation.</param>
    /// <param name="what">What was being read, as <c>access policy declaration</c>.</param>
    /// <param name="exception">The failure.</param>
    /// <param name="ct">Cancels the write.</param>
    /// <exception cref="ArgumentNullException"><paramref name="io"/> or <paramref name="exception"/> is <see langword="null"/>.</exception>
    public static async Task<int> Report(InvocationConfiguration io, string what, Exception exception, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(io);
        ArgumentNullException.ThrowIfNull(exception);
        var detail = exception is FormatException || (exception is IOException && exception.Message.StartsWith("The file ", StringComparison.Ordinal)) ? exception.Message : "The file cannot be read.";
        await io.Error.WriteLineAsync($"Invalid {what}: {detail}".AsMemory(), ct).ConfigureAwait(false);
        return ToolExitCodes.NoResult;
    }
}
